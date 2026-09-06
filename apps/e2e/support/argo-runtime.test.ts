import { test } from "node:test";
import assert from "node:assert/strict";
import { assertSingleOnnxRuntime, transformersCopies } from "./argo-runtime.ts";

test("the installed tree resolves one @huggingface/transformers, so one ONNX Runtime", () => {
  const copies = transformersCopies();
  assert.equal(
    copies.length,
    1,
    `Argo and kokoro-js must share one transformers copy; found:\n${copies.join("\n")}`,
  );
  assertSingleOnnxRuntime();
});

test("assertSingleOnnxRuntime names every duplicate copy it found", () => {
  assert.throws(
    () =>
      assertSingleOnnxRuntime([
        "/repo/node_modules/@huggingface/transformers/dist/transformers.node.cjs",
        "/repo/node_modules/kokoro-js/node_modules/@huggingface/transformers/dist/transformers.node.cjs",
      ]),
    /2 copies of @huggingface\/transformers[\s\S]*kokoro-js\/node_modules[\s\S]*overrides/,
  );
});
