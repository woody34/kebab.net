import assert from "node:assert/strict";
import { test } from "node:test";
import { parseMarkdown, renderSafe, safeUrl } from "./safe-markdown.ts";

test("escapes inline HTML before any generated tags are injected", () => {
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

test("renders headings and paragraphs without malformed nesting", () => {
  assert.equal(
    renderSafe("# Title\n\nBody text."),
    "<h1>Title</h1><p>Body text.</p>",
  );
});

test("renders bold, rules, bullet lists, and the italic disclaimer", () => {
  const html = renderSafe(
    [
      "**Audience:** Reviewers",
      "",
      "---",
      "",
      "## Prerequisites",
      "",
      "- One",
      "- Two",
      "",
      "_Disclaimer text._",
    ].join("\n"),
  );
  assert.equal(
    html,
    "<p><strong>Audience:</strong> Reviewers</p>" +
      "<hr />" +
      "<h2>Prerequisites</h2>" +
      "<ul><li>One</li><li>Two</li></ul>" +
      "<p><em>Disclaimer text.</em></p>",
  );
});

test("renders blockquotes with inline formatting", () => {
  assert.equal(
    renderSafe("> **Compliance note:** Careful."),
    "<blockquote><p><strong>Compliance note:</strong> Careful.</p></blockquote>",
  );
});

test("renders images and unescapes brackets in alt text", () => {
  assert.equal(
    renderSafe("![Click \\[Save\\]](./img/02-save.png)"),
    '<p><img alt="Click [Save]" src="./img/02-save.png" /></p>',
  );
});

test("drops images with non-http(s) schemes, keeping the alt text", () => {
  const html = renderSafe("![x](javascript:alert(1))");
  assert.doesNotMatch(html, /<img/);
  assert.doesNotMatch(html, /javascript:/);
});

test("renders the notifications table with header and escaped pipes", () => {
  const html = renderSafe(
    [
      "| Step | Channel | Message | Recipient |",
      "| --- | --- | --- | --- |",
      "| 1 | Email | A new incident report was submitted | the review team |",
      "| 2 | Slack | Slack message | the quality \\| safety channel |",
    ].join("\n"),
  );
  assert.match(html, /<table><thead><tr><th>Step<\/th>/);
  assert.match(
    html,
    /<td>A new incident report was submitted<\/td><td>the review team<\/td>/,
  );
  assert.match(html, /<td>the quality \| safety channel<\/td>/);
  assert.match(html, /<\/tbody><\/table>/);
});

test("normalizes CRLF bodies so fences and blocks still parse", () => {
  const blocks = parseMarkdown(
    "# T\r\n\r\n```clio-notification\r\n" +
      '{"channel":"email","recipientRole":"x"}\r\n' +
      "```\r\n",
  );
  assert.deepEqual(
    blocks.map((block) => block.kind),
    ["html", "notification"],
  );
  assert.match(
    renderSafe("First.\r\n\r\nSecond."),
    /<p>First\.<\/p><p>Second\.<\/p>/,
  );
});

test("text before and after fences lands in the right blocks", () => {
  const blocks = parseMarkdown(
    [
      "Intro paragraph.",
      "",
      "```clio-standards",
      '{"scope":"article","citations":[]}',
      "```",
      "",
      "Outro paragraph.",
    ].join("\n"),
  );
  assert.equal(blocks.length, 3);
  assert.deepEqual(
    blocks.map((block) => block.kind),
    ["html", "standards", "html"],
  );
  const [before, , after] = blocks;
  assert.ok(before.kind === "html" && before.html.includes("Intro paragraph."));
  assert.ok(after?.kind === "html" && after.html.includes("Outro paragraph."));
});

test("malformed JSON in a fence falls back to escaped text", () => {
  const blocks = parseMarkdown("```clio-video\n{not json}\n```");
  assert.equal(blocks.length, 1);
  const [block] = blocks;
  assert.ok(block.kind === "html");
  assert.match(block.html, /clio-video/);
  assert.match(block.html, /\{not json\}/);
});

test("a fence whose JSON has the wrong shape is skipped, not thrown", () => {
  assert.deepEqual(parseMarkdown('```clio-video\n{"caption":"x"}\n```'), []);
  assert.deepEqual(parseMarkdown("```clio-standards\n[1,2]\n```"), []);
});

test("an unterminated fence renders as escaped text", () => {
  const blocks = parseMarkdown('# T\n\n```clio-video\n{"src":"/x.mp4"');
  assert.ok(blocks.every((block) => block.kind === "html"));
  assert.ok(
    blocks.some(
      (block) => block.kind === "html" && block.html.includes("clio-video"),
    ),
  );
});

test("parses the full narrated-video descriptor into a typed block", () => {
  const blocks = parseMarkdown(
    "```clio-video\n" +
      '{"src":"https://signed.example.test/loop.mp4","caption":null,' +
      '"download":"Download the walkthrough","narrated":true,' +
      '"captions":{"src":"https://signed.example.test/loop.vtt",' +
      '"language":"en-US","label":"English","default":true},' +
      '"chapters":[{"label":"Open the review queue","startSec":0},' +
      '{"label":"Approve the report","startSec":12.5}]}\n' +
      "```",
  );
  assert.deepEqual(blocks, [
    {
      kind: "video",
      src: "https://signed.example.test/loop.mp4",
      caption: null,
      captions: {
        src: "https://signed.example.test/loop.vtt",
        language: "en-US",
        label: "English",
      },
      chapters: [
        { label: "Open the review queue", startSec: 0 },
        { label: "Approve the report", startSec: 12.5 },
      ],
    },
  ]);
});

test("safeUrl allows relative paths and http(s), rejects the rest", () => {
  assert.equal(safeUrl("./_images/a/01.png"), "./_images/a/01.png");
  assert.equal(safeUrl("/assets/walk.mp4"), "/assets/walk.mp4");
  assert.equal(
    safeUrl("https://cdn.example.test/x.png"),
    "https://cdn.example.test/x.png",
  );
  assert.equal(safeUrl("javascript:alert(1)"), null);
  assert.equal(safeUrl("data:text/html,hi"), null);
  assert.equal(safeUrl("//evil.example.test/x"), null);
  assert.equal(safeUrl('https://x.test/a"b'), null);
  assert.equal(safeUrl(null), null);
  assert.equal(safeUrl(""), null);
});
