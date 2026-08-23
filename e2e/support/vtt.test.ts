import { test } from "node:test";
import assert from "node:assert/strict";
import { cuesFromSteps, webvtt } from "./vtt.ts";

test("webvtt stamps cues from step startMs", () => {
  const vtt = webvtt(
    cuesFromSteps([
      { label: "Open", narration: "Open the queue.", startMs: 0 },
      { label: "Approve", narration: "Approve the proposal.", startMs: 1500 },
    ]),
  );
  assert.match(vtt, /^WEBVTT\n/);
  assert.match(vtt, /00:00:00\.000 --> 00:00:01\.500/);
  assert.match(vtt, /Open the queue\./);
  assert.match(vtt, /Approve the proposal\./);
});

test("cues use the first sentence of a multi-line caption", () => {
  const [cue] = cuesFromSteps([
    {
      label: "Nav",
      caption: "The bar at the top is primary navigation.\n\n- Knowledge Base",
      startMs: 0,
    },
  ]);
  assert.equal(cue.text, "The bar at the top is primary navigation.");
});
