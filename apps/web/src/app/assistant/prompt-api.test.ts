import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  createSession,
  findModelApi,
  modelAvailability,
  startsWithoutAsking,
} from "./prompt-api.ts";

describe("startsWithoutAsking", () => {
  it("starts on its own only for a model already on the device", () => {
    assert.equal(startsWithoutAsking("available"), true);
    assert.equal(startsWithoutAsking("downloadable"), false);
    assert.equal(startsWithoutAsking("downloading"), false);
    assert.equal(startsWithoutAsking("unavailable"), false);
  });
});

describe("findModelApi", () => {
  const create = async () => ({ prompt: async () => "" });

  it("finds the current LanguageModel global", () => {
    const api = { availability: async () => "available", create };
    assert.equal(findModelApi({ LanguageModel: api }), api);
  });

  it("finds the older window.ai.languageModel", () => {
    const api = {
      capabilities: async () => ({ available: "readily" }),
      create,
    };
    assert.equal(findModelApi({ ai: { languageModel: api } }), api);
  });

  it("finds the API when it is a class rather than a plain object", () => {
    // Chrome exposes `LanguageModel` as a class: its statics live on a value
    // whose typeof is "function", not "object".
    class LanguageModel {
      static availability = async () => "available";
      static create = create;
    }
    assert.equal(findModelApi({ LanguageModel }), LanguageModel);
  });

  it("returns null where neither exists", () => {
    assert.equal(findModelApi({}), null);
    assert.equal(findModelApi({ LanguageModel: { availability: 1 } }), null);
  });
});

describe("modelAvailability", () => {
  const create = async () => ({ prompt: async () => "" });

  it("passes through the current vocabulary", async () => {
    for (const value of ["available", "downloadable", "downloading"]) {
      const api = { availability: async () => value, create };
      assert.equal(await modelAvailability(api), value);
    }
  });

  it("declares its languages, which is what silences Chrome's warning", async () => {
    let seen: unknown;
    await modelAvailability({
      availability: async (options?: unknown) => {
        seen = options;
        return "available";
      },
      create,
    });
    assert.deepEqual(seen, {
      expectedInputs: [{ type: "text", languages: ["en"] }],
      expectedOutputs: [{ type: "text", languages: ["en"] }],
    });
  });

  it("asks again without the declaration if a build rejects it", async () => {
    let calls = 0;
    const api = {
      availability: async (options?: unknown) => {
        calls += 1;
        if (options) {
          throw new TypeError("unexpected argument");
        }
        return "available";
      },
      create,
    };
    assert.equal(await modelAvailability(api), "available");
    assert.equal(calls, 2);
  });

  it("translates the older vocabulary", async () => {
    const readily = {
      capabilities: async () => ({ available: "readily" }),
      create,
    };
    const later = {
      capabilities: async () => ({ available: "after-download" }),
      create,
    };
    assert.equal(await modelAvailability(readily), "available");
    assert.equal(await modelAvailability(later), "downloadable");
  });

  it("treats no API, an unknown answer, or a throw as unavailable", async () => {
    assert.equal(await modelAvailability(null), "unavailable");
    assert.equal(
      await modelAvailability({ availability: async () => "maybe", create }),
      "unavailable",
    );
    assert.equal(
      await modelAvailability({
        availability: async () => {
          throw new Error("blocked");
        },
        create,
      }),
      "unavailable",
    );
  });
});

interface CreateCall {
  initialPrompts?: { role: string; content: string }[];
  systemPrompt?: string;
  expectedOutputs?: { type: string; languages: string[] }[];
  monitor?: (monitor: {
    addEventListener: (
      type: "downloadprogress",
      listener: (event: { loaded: number; total?: number }) => void,
    ) => void;
  }) => void;
}

function streamOf(chunks: string[]): ReadableStream<string> {
  return new ReadableStream<string>({
    start(controller) {
      for (const chunk of chunks) {
        controller.enqueue(chunk);
      }
      controller.close();
    },
  });
}

describe("createSession", () => {
  it("hands the system prompt to both API shapes", async () => {
    let seen: CreateCall | undefined;
    await createSession(
      {
        availability: async () => "available",
        create: async (options?: CreateCall) => {
          seen = options;
          return { prompt: async () => "" };
        },
      },
      { systemPrompt: "be helpful" },
    );
    assert.equal(seen?.systemPrompt, "be helpful");
    assert.deepEqual(seen?.expectedOutputs, [
      { type: "text", languages: ["en"] },
    ]);
    assert.deepEqual(seen?.initialPrompts, [
      { role: "system", content: "be helpful" },
    ]);
  });

  it("reports download progress as a 0..1 fraction", async () => {
    const seen: number[] = [];
    await createSession(
      {
        availability: async () => "downloadable",
        create: async (options?: CreateCall) => {
          options?.monitor?.({
            addEventListener: (_type, listener) => {
              listener({ loaded: 0.25 });
              listener({ loaded: 50, total: 100 });
              listener({ loaded: 4, total: 2 });
            },
          });
          return { prompt: async () => "" };
        },
      },
      { systemPrompt: "s", onProgress: (fraction) => seen.push(fraction) },
    );
    assert.deepEqual(seen, [0.25, 0.5, 1]);
  });

  it("uses the plain prompt when the caller wants no streaming", async () => {
    const session = await createSession(
      {
        availability: async () => "available",
        create: async () => ({
          prompt: async () => "one shot",
          promptStreaming: () => streamOf(["never"]),
        }),
      },
      { systemPrompt: "s" },
    );
    assert.equal(await session.prompt("q"), "one shot");
  });

  it("streams fragments through onDelta", async () => {
    const session = await createSession(
      {
        availability: async () => "available",
        create: async () => ({
          prompt: async () => "",
          promptStreaming: () => streamOf(["Open ", "Settings."]),
        }),
      },
      { systemPrompt: "s" },
    );
    const deltas: string[] = [];
    const answer = await session.prompt("q", {
      onDelta: (delta) => deltas.push(delta),
    });
    assert.equal(answer, "Open Settings.");
    assert.deepEqual(deltas, ["Open ", "Settings."]);
  });

  it("handles a stream that resends the whole answer each time", async () => {
    const session = await createSession(
      {
        availability: async () => "available",
        create: async () => ({
          prompt: async () => "",
          promptStreaming: () => streamOf(["Open ", "Open Settings."]),
        }),
      },
      { systemPrompt: "s" },
    );
    const deltas: string[] = [];
    const answer = await session.prompt("q", {
      onDelta: (delta) => deltas.push(delta),
    });
    assert.equal(answer, "Open Settings.");
    assert.deepEqual(deltas, ["Open ", "Settings."]);
  });

  it("survives a session with no destroy of its own", async () => {
    const session = await createSession(
      {
        availability: async () => "available",
        create: async () => ({ prompt: async () => "" }),
      },
      { systemPrompt: "s" },
    );
    session.destroy();
  });
});
