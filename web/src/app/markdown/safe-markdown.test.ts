import assert from "node:assert/strict";
import { test } from "node:test";
import { parseMarkdown, renderSafe } from "./safe-markdown.ts";

test("drops inline HTML before any generated tags are injected", () => {
  const html = renderSafe("<script>alert(1)</script>\n\n# Title");
  assert.match(html, /&lt;script&gt;alert\(1\)&lt;\/script&gt;/);
  assert.doesNotMatch(html, /<script>/);
  assert.match(html, /<h1>Title<\/h1>/);
});

test("intercepts the three fenced descriptor languages", () => {
  const blocks = parseMarkdown(
    [
      "# How to file",
      "```clio-video",
      '{"src":"/assets/walk.mp4","caption":"Walkthrough"}',
      "```",
      "```clio-notification",
      '{"channel":"email","recipientRole":"Supervisor"}',
      "```",
      "```clio-standards",
      '{"scope":"article","citations":[{"ref":"p:1","claim":"supports"}]}',
      "```",
    ].join("\n"),
  );
  assert.deepEqual(
    blocks.map((block) => block.kind).filter((kind) => kind !== "html"),
    ["video", "notification", "standards"],
  );
});

test("does not execute attribute breakout in image alt text", () => {
  const html = renderSafe('![x" onerror=alert(1)](y)');
  assert.match(html, /alt="x&quot; onerror=alert\(1\)"/);
});
