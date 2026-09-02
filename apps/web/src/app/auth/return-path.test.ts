import assert from "node:assert/strict";
import { test } from "node:test";
import { inAppPath } from "./return-path.ts";

test("inAppPath keeps same-origin paths and rejects protocol-relative URLs", () => {
  assert.equal(inAppPath("/reviews/abc"), "/reviews/abc");
  assert.equal(inAppPath("/articles/x?tab=diff"), "/articles/x?tab=diff");
  assert.equal(inAppPath("/"), "/");
  assert.equal(inAppPath(null), "/");
  assert.equal(inAppPath("//evil.example"), "/");
  assert.equal(inAppPath("/\\evil.example"), "/");
  assert.equal(inAppPath("https://evil.example"), "/");
  assert.equal(inAppPath("/https://evil.example"), "/");
});
