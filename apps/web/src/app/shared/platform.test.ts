import assert from "node:assert/strict";
import { test } from "node:test";
import { isApplePlatform, shortcutModifier } from "./platform.ts";

test("Apple platforms use Meta, everything else Control", () => {
  assert.equal(
    shortcutModifier({ userAgentData: { platform: "macOS" } }),
    "Meta",
  );
  assert.equal(shortcutModifier({ platform: "MacIntel" }), "Meta");
  assert.equal(shortcutModifier({ platform: "iPhone" }), "Meta");
  assert.equal(shortcutModifier({ platform: "Win32" }), "Control");
  assert.equal(
    shortcutModifier({ userAgentData: { platform: "Linux" } }),
    "Control",
  );
  assert.equal(shortcutModifier(null), "Control");
});

test("the user agent is a fallback only when no platform is reported", () => {
  assert.equal(isApplePlatform({ userAgent: "Mozilla/5.0 (Macintosh)" }), true);
  assert.equal(
    isApplePlatform({
      platform: "Win32",
      userAgent: "Mozilla/5.0 (Macintosh)",
    }),
    false,
  );
});
