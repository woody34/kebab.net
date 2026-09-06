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

test("a stored asset renders responsively at the column's width", () => {
  const html = renderSafe("![Step one](/assets/slug/rev/01.png)", {
    images: new Map([
      ["/assets/slug/rev/01.png", { width: 2880, height: 1620 }],
    ]),
  });
  assert.match(html, /src="\/assets\/slug\/rev\/01\.png\?w=720&amp;f=auto"/);
  assert.match(html, /width="2880" height="1620"/);
  assert.match(html, /sizes="\(max-width: 720px\) 100vw, 720px"/);
});

// Angular's sanitiser drops anything outside its allowlist from [innerHTML],
// so emitting these here would be silently thrown away; the directive adds
// them to the live DOM instead.
test("emits only attributes that survive the sanitiser", () => {
  const html = renderSafe("![Step one](/assets/slug/rev/01.png)");
  assert.doesNotMatch(html, /<button/);
  assert.doesNotMatch(html, /loading=/);
  assert.doesNotMatch(html, /decoding=/);
});

test("srcset never offers a width the source cannot fill", () => {
  const html = renderSafe("![Narrow](/assets/slug/rev/01.png)", {
    images: new Map([["/assets/slug/rev/01.png", { width: 800, height: 600 }]]),
  });
  assert.match(html, /360w/);
  assert.match(html, /720w/);
  assert.doesNotMatch(html, /1080w/);
});

test("an image of unknown size still renders, without a reserved box", () => {
  const html = renderSafe("![Unknown](/assets/slug/rev/01.png)");
  assert.match(html, /<img /);
  assert.doesNotMatch(html, /width="/);
  assert.match(html, /srcset=/);
});

test("media the ingest never stored renders as a labelled placeholder", () => {
  const html = renderSafe("![Open the queue](./_images/slug/01-queue.png)");
  assert.doesNotMatch(html, /<img/);
  assert.match(html, /class="missing-media/);
  assert.match(html, /aria-label="Screenshot not available: Open the queue"/);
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

test("renders numbered steps as an ordered list", () => {
  const html = renderSafe(
    "Do this:\n1. Open **Contracts**\n2. Pick one\n3) Export",
  );
  assert.match(html, /<p>Do this:<\/p>/);
  assert.match(
    html,
    /<ol><li>Open <strong>Contracts<\/strong><\/li><li>Pick one<\/li><li>Export<\/li><\/ol>/,
  );
});

test("renders code spans and emphasis without restyling code contents", () => {
  const html = renderSafe("Run `npm **test**` then *check* the log");
  assert.match(html, /<code>npm \*\*test\*\*<\/code>/);
  assert.match(html, /<em>check<\/em>/);
  assert.doesNotMatch(html, /<code>npm <strong>/);
});
