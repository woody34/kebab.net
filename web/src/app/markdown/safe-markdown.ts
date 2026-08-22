export interface VideoCaptions {
  src: string;
  language: string;
  label: string;
}

export interface VideoChapter {
  label: string;
  startSec: number;
}

export interface StandardsCitation {
  ref: string;
  claim: string;
}

export type ArticleBlock =
  | { kind: "html"; html: string }
  | {
      kind: "video";
      src: string;
      caption: string | null;
      captions: VideoCaptions | null;
      chapters: VideoChapter[];
    }
  | {
      kind: "notification";
      channel: string;
      message: string;
      recipient: string;
    }
  | { kind: "standards"; scope: string; citations: StandardsCitation[] };

/**
 * Allow only same-document paths and http(s) URLs; anything with another
 * scheme (javascript:, data:, ...), a protocol-relative host, or characters
 * that could break out of an attribute or CSS url() is rejected.
 */
export function safeUrl(value: string | null | undefined): string | null {
  if (!value) return null;
  const candidate = value.trim();
  if (!candidate || /[\s"\\]/.test(candidate) || candidate.startsWith("//")) {
    return null;
  }
  const scheme = /^[a-zA-Z][a-zA-Z0-9+.-]*:/.exec(candidate);
  if (scheme) {
    return /^https?:$/i.test(scheme[0]) ? candidate : null;
  }
  return candidate;
}

/**
 * Split the article body into renderable blocks: fenced clio-* descriptors
 * become typed payload blocks, everything between them becomes escaped HTML.
 * A fence with unparseable JSON falls back to escaped text; a fence whose
 * JSON parses but has the wrong shape is skipped rather than thrown at render.
 */
export function parseMarkdown(source: string): ArticleBlock[] {
  const normalized = source.replace(/\r\n/g, "\n");
  const blocks: ArticleBlock[] = [];
  const fence =
    /^```(clio-video|clio-notification|clio-standards)\n([\s\S]*?)\n```[ \t]*$/gm;
  const pushHtml = (text: string): void => {
    const html = renderSafe(text);
    if (html) blocks.push({ kind: "html", html });
  };
  let cursor = 0;
  let match: RegExpExecArray | null;
  while ((match = fence.exec(normalized))) {
    if (match.index > cursor) pushHtml(normalized.slice(cursor, match.index));
    cursor = match.index + match[0].length;
    let payload: unknown;
    try {
      payload = JSON.parse(match[2] ?? "");
    } catch {
      pushHtml(match[0]);
      continue;
    }
    const block = descriptorBlock(match[1] ?? "", payload);
    if (block) blocks.push(block);
  }
  if (cursor < normalized.length) pushHtml(normalized.slice(cursor));
  return blocks;
}

/**
 * Render the Markdown the server-side generator emits (headings, bold,
 * images, blockquotes, bullet lists, tables, horizontal rules, an italic
 * disclaimer paragraph) as HTML. Escape-first policy: every character of the
 * source is HTML-escaped before any tag is built, so article markup can never
 * reach the DOM as live HTML.
 */
export function renderSafe(markdown: string): string {
  const state = newBlockState();
  for (const line of escapeHtml(markdown).split("\n")) {
    renderLine(line.trim(), state);
  }
  flushAll(state);
  return state.html.join("");
}

/** Open-block accumulators for the line-by-line Markdown pass. */
interface BlockState {
  html: string[];
  paragraph: string[];
  list: string[];
  quote: string[];
  table: string[];
}

type OpenBlock = "paragraph" | "list" | "quote" | "table";

function newBlockState(): BlockState {
  return { html: [], paragraph: [], list: [], quote: [], table: [] };
}

function escapeHtml(markdown: string): string {
  return markdown
    .replace(/\r\n/g, "\n")
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
}

function renderLine(trimmed: string, state: BlockState): void {
  if (!trimmed) {
    flushAll(state);
    return;
  }
  const heading = /^(#{1,3}) (.+)$/.exec(trimmed);
  if (heading) {
    flushAll(state);
    const level = (heading[1] ?? "#").length;
    state.html.push(`<h${level}>${inline(heading[2] ?? "")}</h${level}>`);
    return;
  }
  if (/^-{3,}$/.test(trimmed)) {
    flushAll(state);
    state.html.push("<hr />");
    return;
  }
  const quoted = /^&gt; ?(.*)$/.exec(trimmed);
  if (quoted) {
    continueBlock(state, "quote", quoted[1] ?? "");
    return;
  }
  const bullet = /^- (.+)$/.exec(trimmed);
  if (bullet) {
    continueBlock(state, "list", bullet[1] ?? "");
    return;
  }
  if (/^\|.*\|$/.test(trimmed)) {
    continueBlock(state, "table", trimmed);
    return;
  }
  continueBlock(state, "paragraph", trimmed);
}

/** Close every open block except `keep`, then append `line` to it. */
function continueBlock(state: BlockState, keep: OpenBlock, line: string): void {
  if (keep !== "paragraph") flushParagraph(state);
  if (keep !== "list") flushList(state);
  if (keep !== "quote") flushQuote(state);
  if (keep !== "table") flushTable(state);
  state[keep].push(line);
}

function flushAll(state: BlockState): void {
  flushParagraph(state);
  flushList(state);
  flushQuote(state);
  flushTable(state);
}

function flushParagraph(state: BlockState): void {
  if (!state.paragraph.length) return;
  const text = state.paragraph.join(" ").trim();
  state.paragraph = [];
  if (!text) return;
  const italic = /^_(.+)_$/.exec(text);
  state.html.push(
    italic
      ? `<p><em>${inline(italic[1] ?? "")}</em></p>`
      : `<p>${inline(text)}</p>`,
  );
}

function flushList(state: BlockState): void {
  if (state.list.length) {
    state.html.push(
      `<ul>${state.list.map((item) => `<li>${inline(item)}</li>`).join("")}</ul>`,
    );
    state.list = [];
  }
}

function flushQuote(state: BlockState): void {
  if (state.quote.length) {
    state.html.push(
      `<blockquote><p>${state.quote.map(inline).join("<br />")}</p></blockquote>`,
    );
    state.quote = [];
  }
}

function flushTable(state: BlockState): void {
  if (state.table.length) {
    state.html.push(renderTable(state.table));
    state.table = [];
  }
}

function renderTable(lines: string[]): string {
  const rows = lines.map(splitRow);
  let bodyRows = rows;
  let header: string[] | null = null;
  const separator = rows[1];
  if (
    rows.length >= 2 &&
    separator !== undefined &&
    separator.every((cell) => /^:?-{3,}:?$/.test(cell))
  ) {
    header = rows[0] ?? null;
    bodyRows = rows.slice(2);
  }
  const head = header
    ? `<thead><tr>${header.map((cell) => `<th>${inline(cell)}</th>`).join("")}</tr></thead>`
    : "";
  const body = bodyRows
    .map(
      (row) =>
        `<tr>${row.map((cell) => `<td>${inline(cell)}</td>`).join("")}</tr>`,
    )
    .join("");
  return `<table>${head}<tbody>${body}</tbody></table>`;
}

function splitRow(row: string): string[] {
  const inner = row.replace(/^\|/, "").replace(/\|$/, "");
  return inner
    .split(/(?<!\\)\|/)
    .map((cell) => cell.trim().replace(/\\\|/g, "|"));
}

function inline(text: string): string {
  return text
    .replace(
      /!\[((?:\\.|[^\\\]])*)\]\(([^)\s]*)\)/g,
      (_whole, alt: string, src: string) => {
        const safe = safeUrl(src);
        if (!safe) {
          return unescapeMarkdown(alt);
        }
        return `<img alt="${attr(unescapeMarkdown(alt))}" src="${attr(safe)}" />`;
      },
    )
    .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>");
}

function unescapeMarkdown(text: string): string {
  return text.replace(/\\([\\[\]])/g, "$1");
}

function attr(value: string): string {
  return value.replace(/"/g, "&quot;");
}

function descriptorBlock(
  language: string,
  payload: unknown,
): ArticleBlock | null {
  if (
    typeof payload !== "object" ||
    payload === null ||
    Array.isArray(payload)
  ) {
    return null;
  }
  const data = payload as Record<string, unknown>;
  if (language === "clio-video") return videoBlock(data);
  if (language === "clio-notification") return notificationBlock(data);
  return standardsBlock(data);
}

function videoBlock(data: Record<string, unknown>): ArticleBlock | null {
  const src = typeof data["src"] === "string" ? safeUrl(data["src"]) : null;
  if (!src) return null;
  const caption =
    typeof data["caption"] === "string" && data["caption"]
      ? data["caption"]
      : null;
  return {
    kind: "video",
    src,
    caption,
    captions: videoCaptions(data["captions"]),
    chapters: videoChapters(data["chapters"]),
  };
}

function videoCaptions(value: unknown): VideoCaptions | null {
  if (typeof value !== "object" || value === null) return null;
  const data = value as Record<string, unknown>;
  const src = typeof data["src"] === "string" ? safeUrl(data["src"]) : null;
  const language = data["language"];
  const label = data["label"];
  if (!src || typeof language !== "string" || typeof label !== "string") {
    return null;
  }
  return { src, language, label };
}

function videoChapters(value: unknown): VideoChapter[] {
  if (!Array.isArray(value)) return [];
  const chapters: VideoChapter[] = [];
  for (const entry of value) {
    if (typeof entry !== "object" || entry === null) continue;
    const data = entry as Record<string, unknown>;
    const label = data["label"];
    const startSec = data["startSec"];
    if (
      typeof label === "string" &&
      typeof startSec === "number" &&
      Number.isFinite(startSec)
    ) {
      chapters.push({ label, startSec });
    }
  }
  return chapters;
}

function notificationBlock(data: Record<string, unknown>): ArticleBlock | null {
  const channel = data["channel"];
  const recipient = data["recipientRole"];
  if (typeof channel !== "string" || typeof recipient !== "string") {
    return null;
  }
  const subject = typeof data["subject"] === "string" ? data["subject"] : null;
  const templateId =
    typeof data["templateId"] === "string" ? data["templateId"] : null;
  return {
    kind: "notification",
    channel,
    message: subject ?? templateId ?? "",
    recipient,
  };
}

function standardsBlock(data: Record<string, unknown>): ArticleBlock | null {
  const scope = data["scope"];
  const entries = data["citations"];
  if (typeof scope !== "string" || !Array.isArray(entries)) return null;
  const citations: StandardsCitation[] = [];
  for (const entry of entries) {
    if (typeof entry !== "object" || entry === null) continue;
    const citation = entry as Record<string, unknown>;
    const ref = citation["ref"];
    const claim = citation["claim"];
    if (typeof ref === "string" && typeof claim === "string") {
      citations.push({ ref, claim });
    }
  }
  return { kind: "standards", scope, citations };
}
