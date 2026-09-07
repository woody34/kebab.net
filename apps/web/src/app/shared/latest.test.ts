import assert from "node:assert/strict";
import { test } from "node:test";
import { Latest } from "./latest.ts";

test("the newest begin() wins", () => {
  const latest = new Latest();
  const first = latest.begin();
  assert.equal(first(), true);
  const second = latest.begin();
  assert.equal(first(), false);
  assert.equal(second(), true);
});

test("reset() supersedes in-flight work without starting new work", () => {
  const latest = new Latest();
  const current = latest.begin();
  latest.reset();
  assert.equal(current(), false);
  assert.equal(latest.begin()(), true);
});
