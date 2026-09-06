import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { fallbackAvailability, supportsWebGpu } from "./web-llm.ts";

describe("supportsWebGpu", () => {
  it("needs an actual gpu handle, not just the property", () => {
    assert.equal(supportsWebGpu({ gpu: {} } as unknown as Navigator), true);
    assert.equal(
      supportsWebGpu({ gpu: undefined } as unknown as Navigator),
      false,
    );
    assert.equal(supportsWebGpu({} as unknown as Navigator), false);
  });
});

describe("fallbackAvailability", () => {
  it("is unavailable without WebGPU, whatever the cache says", () => {
    assert.equal(fallbackAvailability(false, true), "unavailable");
    assert.equal(fallbackAvailability(false, false), "unavailable");
  });

  it("is a download the first time and available once cached", () => {
    assert.equal(fallbackAvailability(true, false), "downloadable");
    assert.equal(fallbackAvailability(true, true), "available");
  });
});
