import { test } from "node:test";
import assert from "node:assert/strict";
import {
  freezeHolds,
  retimeSteps,
  scenesFromSteps,
  schedulePlacements,
  timingFromSteps,
} from "./scenes.ts";

const steps = [
  {
    id: "sign-in",
    label: "Sign in",
    screenshotFilename: "01.png",
    narration: "Open the knowledge base and sign in.",
    startMs: 290,
  },
  {
    id: "nav",
    label: "Read the nav",
    screenshotFilename: "02.png",
    narration: "The top bar is primary navigation.",
    startMs: 1343,
  },
];

test("scenesFromSteps uses narration, not the long caption, as spoken text", () => {
  const scenes = scenesFromSteps([
    {
      ...steps[0],
      caption: "A long caption.\n\n- Knowledge Base",
    },
  ]);
  assert.equal(scenes[0].scene, "sign-in");
  assert.equal(scenes[0].text, "Open the knowledge base and sign in.");
  assert.equal(scenes[0].overlay.text, "Sign in");
});

test("scenesFromSteps refuses duplicate ids, missing narration, and backward timing", () => {
  assert.throws(
    () =>
      scenesFromSteps([
        steps[0],
        { ...steps[1], id: "sign-in" },
      ]),
    /Duplicate scene id/,
  );
  assert.throws(
    () => scenesFromSteps([{ ...steps[0], narration: "  " }]),
    /missing narration/,
  );
  assert.throws(
    () =>
      scenesFromSteps([
        steps[0],
        { ...steps[1], startMs: 100 },
      ]),
    /before the previous scene/,
  );
});

test("schedulePlacements pushes overlapping TTS past the previous clip", () => {
  const placements = schedulePlacements(steps, { "sign-in": 4000, nav: 3500 });
  assert.equal(placements[0].startMs, 290);
  assert.equal(placements[0].endMs, 4290);
  assert.equal(placements[1].startMs, 4390);
  assert.equal(placements[1].endMs, 7890);
});

test("freezeHolds stretch each capture gap to the sequential TTS timeline", () => {
  const placements = schedulePlacements(steps, { "sign-in": 4000, nav: 3500 });
  const { specs, resolved } = freezeHolds(steps, placements, 7533);
  const signIn = specs.find((spec) => spec.scene === "sign-in");
  assert.ok(signIn);
  assert.equal(signIn.atMs, 1);
  assert.equal(signIn.durationMs, 4390 - 290 - (1343 - 290));
  assert.equal(resolved[0].absoluteMs, 291);
  const nav = specs.find((spec) => spec.scene === "nav");
  assert.equal(nav, undefined);
});

test("retimeSteps writes chapter startMs from the aligned timeline", () => {
  const placements = schedulePlacements(steps, { "sign-in": 4000, nav: 3500 });
  const retimed = retimeSteps(steps, placements);
  assert.equal(retimed[0].startMs, 290);
  assert.equal(retimed[1].startMs, 4390);
  assert.equal(timingFromSteps(steps).nav, 1343);
});
