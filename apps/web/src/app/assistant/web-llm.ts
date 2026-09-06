import type {
  AssistantSession,
  CreateSessionOptions,
  ModelAvailability,
} from "./prompt-api";

/**
 * The fallback model, for every browser that has no model of its own. WebLLM
 * downloads Qwen 2.5 0.5B once (~400MB, cached by the browser) and runs it on
 * WebGPU, so the assistant is not Chrome-only and needs no browser flags.
 *
 * The library is a megabyte of JavaScript and most visits never load a model,
 * so every entry point here imports it dynamically. Nothing from this module
 * reaches the initial bundle.
 */
export const WEB_LLM_MODEL = "Qwen2.5-0.5B-Instruct-q4f16_1-MLC";

/** Where WebLLM keeps downloaded weights. */
const WEIGHT_CACHE = "webllm/model";
/** Written once a load succeeds, so a return visit can start without asking. */
const CACHED_KEY = "kb.assistant.webllm";

/** Answers are short and grounded; a low temperature keeps them close. */
const TEMPERATURE = 0.3;
const MAX_TOKENS = 220;
/** Room for the article passages inside a 4k context window. */
const HISTORY_TURNS = 1;

interface Turn {
  role: "system" | "user" | "assistant";
  content: string;
}

export function supportsWebGpu(nav: Navigator): boolean {
  return "gpu" in nav && Boolean((nav as { gpu?: unknown }).gpu);
}

/**
 * WebGPU is the hard requirement; a model already in the browser's cache is
 * the difference between starting quietly and asking first.
 */
export function fallbackAvailability(
  hasWebGpu: boolean,
  cached: boolean,
): ModelAvailability {
  if (!hasWebGpu) {
    return "unavailable";
  }
  return cached ? "available" : "downloadable";
}

export async function webLlmAvailability(
  nav: Navigator,
): Promise<ModelAvailability> {
  return fallbackAvailability(supportsWebGpu(nav), await isCached());
}

/**
 * Cheap enough to run on every page load: a marker this app wrote plus the
 * cache WebLLM writes into. Asking the library itself would mean loading it
 * for visitors who never open the assistant.
 */
async function isCached(): Promise<boolean> {
  try {
    if (localStorage.getItem(CACHED_KEY) !== WEB_LLM_MODEL) {
      return false;
    }
    return (await caches.keys()).includes(WEIGHT_CACHE);
  } catch {
    // No storage, or an insecure context: treat it as a fresh download.
    return false;
  }
}

function markCached(): void {
  try {
    localStorage.setItem(CACHED_KEY, WEB_LLM_MODEL);
  } catch {
    // Storage denied: the model still works, it just asks again next time.
  }
}

/** Load the fallback model and wrap it in the same session the store uses. */
export async function createWebLlmSession(
  options: CreateSessionOptions,
): Promise<AssistantSession> {
  const { CreateMLCEngine } = await import("@mlc-ai/web-llm");
  const engine = await CreateMLCEngine(WEB_LLM_MODEL, {
    initProgressCallback: (report) => options.onProgress?.(report.progress),
  });
  markCached();

  const system: Turn = { role: "system", content: options.systemPrompt };
  // WebLLM is stateless per request, so the transcript is kept here. Only the
  // bare question is remembered, never the article passages that came with
  // it: a 4k window cannot afford to carry those forward.
  let history: Turn[] = [];

  return {
    async prompt(text, ask) {
      const messages = [...history, { role: "user" as const, content: text }];
      const stream = await engine.chat.completions.create({
        stream: true,
        messages: [system, ...messages],
        temperature: TEMPERATURE,
        max_tokens: MAX_TOKENS,
      });
      const stop = () => void engine.interruptGenerate();
      ask?.signal?.addEventListener("abort", stop, { once: true });
      let answer = "";
      try {
        for await (const chunk of stream) {
          const delta = chunk.choices[0]?.delta?.content ?? "";
          if (!delta) {
            continue;
          }
          answer += delta;
          ask?.onDelta?.(delta);
        }
      } finally {
        ask?.signal?.removeEventListener("abort", stop);
      }
      const kept: Turn[] = [
        ...history,
        { role: "user", content: ask?.remember ?? text },
        { role: "assistant", content: answer },
      ];
      history = kept.slice(-HISTORY_TURNS * 2);
      return answer;
    },
    destroy() {
      void engine.unload();
    },
  };
}
