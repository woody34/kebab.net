import { test } from "node:test";
import assert from "node:assert/strict";
import {
  capturingDocs,
  cubicBezier,
  easeInOutCubic,
  lerp,
  mulberry32,
  pointerPath,
  targetPoint,
} from "./humanize.ts";

test("pointerPath starts at from and ends at to", () => {
  const rand = mulberry32(1);
  const from = { x: 10, y: 20 };
  const to = { x: 400, y: 280 };
  const path = pointerPath(from, to, rand);
  assert.deepEqual(path[0], from);
  assert.deepEqual(path[path.length - 1], to);
  assert.ok(path.length >= 8);
});

test("pointerPath bows off the straight line for a long move", () => {
  const path = pointerPath({ x: 0, y: 0 }, { x: 400, y: 0 }, mulberry32(7));
  const maxBend = Math.max(...path.map((point) => Math.abs(point.y)));
  assert.ok(maxBend > 8, `expected a curve, max |y| was ${maxBend}`);
});

test("pointerPath is a short hop when the cursor is already there", () => {
  const path = pointerPath({ x: 50, y: 50 }, { x: 50.5, y: 50.2 }, mulberry32(3));
  assert.equal(path.length, 2);
});

test("targetPoint stays inside the padded box", () => {
  const rand = mulberry32(11);
  const box = { x: 100, y: 80, width: 200, height: 40 };
  for (let i = 0; i < 20; i += 1) {
    const point = targetPoint(box, rand);
    assert.ok(point.x > box.x);
    assert.ok(point.x < box.x + box.width);
    assert.ok(point.y > box.y);
    assert.ok(point.y < box.y + box.height);
  }
});

test("cubicBezier at 0 and 1 is the endpoints", () => {
  const a = { x: 0, y: 0 };
  const b = { x: 10, y: 40 };
  const c = { x: 80, y: 40 };
  const d = { x: 100, y: 0 };
  assert.deepEqual(cubicBezier(a, b, c, d, 0), a);
  assert.deepEqual(cubicBezier(a, b, c, d, 1), d);
});

test("easeInOutCubic is 0 at start, 1 at end, 0.5 at mid", () => {
  assert.equal(easeInOutCubic(0), 0);
  assert.equal(easeInOutCubic(1), 1);
  assert.equal(easeInOutCubic(0.5), 0.5);
});

test("lerp interpolates", () => {
  assert.equal(lerp(10, 20, 0), 10);
  assert.equal(lerp(10, 20, 1), 20);
  assert.equal(lerp(10, 20, 0.5), 15);
});

test("capturingDocs follows CAPTURE_DOCS", () => {
  const previous = process.env.CAPTURE_DOCS;
  delete process.env.CAPTURE_DOCS;
  assert.equal(capturingDocs(), false);
  process.env.CAPTURE_DOCS = "1";
  assert.equal(capturingDocs(), true);
  process.env.CAPTURE_DOCS = "0";
  assert.equal(capturingDocs(), false);
  if (previous === undefined) {
    delete process.env.CAPTURE_DOCS;
  } else {
    process.env.CAPTURE_DOCS = previous;
  }
});
