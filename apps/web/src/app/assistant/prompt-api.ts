/**
 * Adapter over the browser's built-in, on-device language model. Chrome and
 * Edge ship one; nothing typed into the assistant leaves the machine.
 *
 * Two shapes exist in the wild: the current `LanguageModel` global and the
 * older `window.ai.languageModel`. Both are normalized here so the store and
 * its tests never branch on which browser is hosting, and so a browser
 * without either simply reports "unavailable".
 */

export type ModelAvailability =
  "unavailable" | "downloadable" | "downloading" | "available";

export interface AskOptions {
  signal?: AbortSignal;
  /** Called with each new fragment while the answer streams in. */
  onDelta?: (delta: string) => void;
  /**
   * The bare question, for engines that keep their own transcript. The text
   * actually sent carries the article passages too, and those are far too
   * large to carry forward into later turns.
   */
  remember?: string;
  /**
   * Constrain the reply to this JSON schema. Used for the one-shot routing
   * question (which tool, what argument); the reply is not streamed and
   * engines that keep a transcript leave it out.
   */
  json?: object;
}

/** The one session shape the rest of the app knows about. */
export interface AssistantSession {
  prompt(text: string, options?: AskOptions): Promise<string>;
  destroy(): void;
}

export interface CreateSessionOptions {
  systemPrompt: string;
  signal?: AbortSignal;
  /** Download progress as a 0..1 fraction, when the model is being fetched. */
  onProgress?: (fraction: number) => void;
}

interface DownloadProgressEvent {
  loaded: number;
  total?: number;
}

interface CreateMonitor {
  addEventListener(
    type: "downloadprogress",
    listener: (event: DownloadProgressEvent) => void,
  ): void;
}

interface PlatformMessage {
  role: "system" | "user" | "assistant";
  content: string;
}

interface LanguageExpectation {
  type: "text";
  languages: string[];
}

interface LanguageExpectations {
  expectedInputs: LanguageExpectation[];
  expectedOutputs: LanguageExpectation[];
}

/**
 * Chrome warns on any request that does not declare its languages, because a
 * model cannot attest to output safety without knowing them. Every call that
 * accepts the declaration gets it, availability checks included. The reader
 * UI is English and so are the articles the answers are grounded in.
 */
const ENGLISH: LanguageExpectations = {
  expectedInputs: [{ type: "text", languages: ["en"] }],
  expectedOutputs: [{ type: "text", languages: ["en"] }],
};

interface PlatformCreateOptions {
  initialPrompts?: PlatformMessage[];
  systemPrompt?: string;
  signal?: AbortSignal;
  monitor?: (monitor: CreateMonitor) => void;
  expectedInputs?: LanguageExpectation[];
  expectedOutputs?: LanguageExpectation[];
}

interface PlatformSession {
  prompt(
    text: string,
    options?: { signal?: AbortSignal; responseConstraint?: object },
  ): Promise<string>;
  promptStreaming?: (
    text: string,
    options?: { signal?: AbortSignal },
  ) => ReadableStream<string> | AsyncIterable<string>;
  destroy?: () => void;
}

/** Current shape: `LanguageModel.availability()` / `.create()`. */
export interface ModernModelApi {
  availability(options?: LanguageExpectations): Promise<string>;
  create(options?: PlatformCreateOptions): Promise<PlatformSession>;
}

/** Older shape: `window.ai.languageModel.capabilities()` / `.create()`. */
export interface LegacyModelApi {
  capabilities(): Promise<{ available?: string }>;
  create(options?: PlatformCreateOptions): Promise<PlatformSession>;
}

export type ModelApi = ModernModelApi | LegacyModelApi;

/** Locate whichever built-in model API this browser exposes, if any. */
export function findModelApi(scope: unknown): ModelApi | null {
  const modern = member(scope, "LanguageModel");
  if (
    isFunction(member(modern, "availability")) &&
    isFunction(member(modern, "create"))
  ) {
    return modern as ModernModelApi;
  }
  const legacy = member(member(scope, "ai"), "languageModel");
  if (
    isFunction(member(legacy, "capabilities")) &&
    isFunction(member(legacy, "create"))
  ) {
    return legacy as LegacyModelApi;
  }
  return null;
}

/**
 * Whether a model can be used, and whether using it means a download first.
 * Any unrecognized answer counts as unavailable: showing the entry point and
 * then failing to load is worse than never showing it.
 */
export async function modelAvailability(
  api: ModelApi | null,
): Promise<ModelAvailability> {
  if (!api) {
    return "unavailable";
  }
  try {
    if ("availability" in api) {
      return normalizeAvailability(await availabilityOf(api));
    }
    const capabilities = await api.capabilities();
    return normalizeAvailability(capabilities?.available);
  } catch {
    return "unavailable";
  }
}

/**
 * Whether the agent may start on its own. Only a model already on the device
 * qualifies: attaching to it is instant and costs no bandwidth. "downloadable"
 * and "downloading" both mean bytes over the network, which stays a decision
 * for the person using the browser.
 */
export function startsWithoutAsking(availability: ModelAvailability): boolean {
  return availability === "available";
}

/**
 * Ask with the language declaration, and fall back to asking without it. A
 * build that rejects the argument would otherwise report "unavailable" and
 * hide the assistant outright, which is a worse outcome than a console
 * warning.
 */
async function availabilityOf(api: ModernModelApi): Promise<string> {
  try {
    return await api.availability(ENGLISH);
  } catch {
    return await api.availability();
  }
}

function normalizeAvailability(value: unknown): ModelAvailability {
  switch (value) {
    case "available":
    case "readily":
      return "available";
    case "downloadable":
    case "after-download":
      return "downloadable";
    case "downloading":
      return "downloading";
    default:
      return "unavailable";
  }
}

/** Create a session, reporting download progress while the model arrives. */
export async function createSession(
  api: ModelApi,
  options: CreateSessionOptions,
): Promise<AssistantSession> {
  const session = await api.create({
    initialPrompts: [{ role: "system", content: options.systemPrompt }],
    ...ENGLISH,
    // The older shape ignores initialPrompts and reads systemPrompt instead.
    systemPrompt: options.systemPrompt,
    signal: options.signal,
    monitor: (monitor) => {
      monitor.addEventListener("downloadprogress", (event) => {
        const total = event.total ?? 1;
        const fraction = total > 0 ? event.loaded / total : 0;
        // Chrome reports a 0..1 fraction with no total; older builds report
        // bytes against a total. Clamping covers both without branching.
        options.onProgress?.(Math.max(0, Math.min(1, fraction)));
      });
    },
  });
  return wrap(session);
}

function wrap(session: PlatformSession): AssistantSession {
  return {
    async prompt(text, options) {
      if (options?.json) {
        return session.prompt(text, {
          signal: options.signal,
          responseConstraint: options.json,
        });
      }
      const stream = options?.onDelta
        ? session.promptStreaming?.(text, { signal: options.signal })
        : undefined;
      if (!stream) {
        return session.prompt(text, { signal: options?.signal });
      }
      let answer = "";
      for await (const chunk of iterate(stream)) {
        // Current builds stream fragments; older ones re-send the whole
        // answer each time. Detecting the overlap handles both.
        const delta =
          chunk.startsWith(answer) && chunk.length >= answer.length
            ? chunk.slice(answer.length)
            : chunk;
        if (!delta) {
          continue;
        }
        answer += delta;
        options?.onDelta?.(delta);
      }
      return answer;
    },
    destroy() {
      session.destroy?.();
    },
  };
}

function iterate(
  stream: ReadableStream<string> | AsyncIterable<string>,
): AsyncIterable<string> {
  if (Symbol.asyncIterator in stream) {
    return stream as AsyncIterable<string>;
  }
  const reader = (stream as ReadableStream<string>).getReader();
  return {
    async *[Symbol.asyncIterator]() {
      try {
        for (;;) {
          const { done, value } = await reader.read();
          if (done) {
            return;
          }
          if (typeof value === "string") {
            yield value;
          }
        }
      } finally {
        reader.releaseLock();
      }
    },
  };
}

/**
 * Read a property off an object *or* a function. `LanguageModel` is a class,
 * so its `availability` and `create` hang off a function value; an
 * object-only lookup here silently reports every Chrome as unsupported.
 */
function member(target: unknown, key: string): unknown {
  if (target === null || target === undefined) {
    return undefined;
  }
  return typeof target === "object" || typeof target === "function"
    ? (target as Record<string, unknown>)[key]
    : undefined;
}

function isFunction(value: unknown): boolean {
  return typeof value === "function";
}
