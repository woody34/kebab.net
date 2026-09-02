import { test } from "node:test";
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const e2eRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
const kebabRoot = join(e2eRoot, "..", "..");
const win = process.platform === "win32";

test("docs-capture runs Playwright via the e2e capture script so cwd is e2e", () => {
  const source = readFileSync(join(kebabRoot, "scripts", "docs-capture.mjs"), "utf8");
  assert.match(source, /"--prefix", "apps\/e2e", "run", "capture"/);
  assert.equal(source.includes(`"exec", "--", "playwright", "test"`), false);
});

test("playwright config only scans specs, not plugin tests under plugins/", () => {
  const source = readFileSync(join(e2eRoot, "playwright.config.ts"), "utf8");
  assert.match(source, /testDir:\s*"\.\/specs"/);
});

test("e2e capture --list is the seed and three how-tos, not plugin tests", () => {
  const result = spawnSync(win ? "npm.cmd" : "npm", ["run", "capture", "--", "--list"], {
    cwd: e2eRoot,
    encoding: "utf8",
    env: process.env,
    shell: win,
  });
  const out = `${result.stdout}\n${result.stderr}`;
  assert.equal(result.status, 0, out);
  assert.match(out, /Total: 4 tests in 4 files/);
  assert.match(out, /seed\.setup\.ts/);
  assert.doesNotMatch(out, /boot\.test/);
  assert.doesNotMatch(out, /better-auth/);
});
