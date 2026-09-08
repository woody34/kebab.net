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
  | { kind: "standards"; scope: string; citations: StandardsCitation[] }
  | { kind: "missing-media"; filename: string; label: string };

export type VideoBlock = Extract<ArticleBlock, { kind: "video" }>;

/** Intrinsic size of one image, as measured by the server at ingest. */
export interface ImageSize {
  width: number;
  height: number;
}

/** Rendering context: what the caller knows that the Markdown does not. */
export interface RenderOptions {
  /** Intrinsic sizes keyed by the URL that appears in the body. */
  images?: ReadonlyMap<string, ImageSize>;
}

/**
 * Must match the width allowlist the assets endpoint accepts. A width outside
 * it is rejected there, so inventing one here would produce a 400 rather than
 * a smaller image.
 */
const DERIVATIVE_WIDTHS = [360, 720, 1080, 1440, 2160] as const;

/** The widest the article column ever renders an image. */
const RENDERED_WIDTH = 720;

/**
 * Only same-origin stored assets can be resized — the endpoint that does the
 * work is ours. An absolute URL somewhere else is left exactly as written.
 */
function isResizable(url: string): boolean {
  return url.startsWith("/assets/");
}

/**
 * The widest derivative the endpoint will make, and what the full-size preview
 * asks for. It is the top of DERIVATIVE_WIDTHS on purpose: a source narrower
 * than this is never upscaled, the endpoint answers at the source's own size
 * (still compressed to WebP), so requesting it is safe whatever the image
 * measures.
 */
export const PREVIEW_WIDTH = 2160;

/** A derivative URL, for code that assigns it to a DOM property. */
export function derivativeUrl(url: string, width: number): string {
  return `${url}?w=${width}&f=auto`;
}

/** The same URL, escaped for an attribute in the HTML this module generates. */
function derivative(url: string, width: number): string {
  return derivativeUrl(url, width).replaceAll("&", "&amp;");
}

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
export function parseMarkdown(
  source: string,
  options: RenderOptions = {},
): ArticleBlock[] {
  const normalized = source.replace(/\r\n/g, "\n");
  const blocks: ArticleBlock[] = [];
  const fence =
    /^```(clio-video|clio-notification|clio-standards|clio-missing-media)\n([\s\S]*?)\n```[ \t]*$/gm;
  const pushHtml = (text: string): void => {
    const html = renderSafe(text, options);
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
 * Render the Markdown the server-side generator and the assistant emit
 * (headings, bold, emphasis, code spans, images, blockquotes, bullet and
 * numbered lists, tables, horizontal rules, an italic disclaimer paragraph)
 * as HTML. Escape-first policy: every character of the
 * source is HTML-escaped before any tag is built, so article markup can never
 * reach the DOM as live HTML.
 */
export function renderSafe(
  markdown: string,
  options: RenderOptions = {},
): string {
  const state = newBlockState(options);
  for (const line of escapeHtml(markdown).split("\n")) {
    renderLine(line.trim(), state);
  }
  flushAll(state);
  return state.html.join("");
}

/** Open-block accumulators for the line-by-line Markdown pass. */
interface BlockState {
  /** Carried on the state so every inline() call site can reach it. */
  options: RenderOptions;
  html: string[];
  paragraph: string[];
  list: string[];
  olist: string[];
  quote: string[];
  table: string[];
}

type OpenBlock = "paragraph" | "list" | "olist" | "quote" | "table";

function newBlockState(options: RenderOptions): BlockState {
  return {
    options,
    html: [],
    paragraph: [],
    list: [],
    olist: [],
    quote: [],
    table: [],
  };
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
    state.html.push(
      `<h${level}>${inline(heading[2] ?? "", state.options)}</h${level}>`,
    );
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
  const bullet = /^[-*] (.+)$/.exec(trimmed);
  if (bullet) {
    continueBlock(state, "list", bullet[1] ?? "");
    return;
  }
  const numbered = /^\d{1,3}[.)] (.+)$/.exec(trimmed);
  if (numbered) {
    continueBlock(state, "olist", numbered[1] ?? "");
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
  if (keep !== "olist") flushOrderedList(state);
  if (keep !== "quote") flushQuote(state);
  if (keep !== "table") flushTable(state);
  state[keep].push(line);
}

function flushAll(state: BlockState): void {
  flushParagraph(state);
  flushList(state);
  flushOrderedList(state);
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
      ? `<p><em>${inline(italic[1] ?? "", state.options)}</em></p>`
      : `<p>${inline(text, state.options)}</p>`,
  );
}

function flushList(state: BlockState): void {
  if (state.list.length) {
    state.html.push(
      `<ul>${state.list.map((item) => `<li>${inline(item, state.options)}</li>`).join("")}</ul>`,
    );
    state.list = [];
  }
}

function flushOrderedList(state: BlockState): void {
  if (state.olist.length) {
    state.html.push(
      `<ol>${state.olist.map((item) => `<li>${inline(item, state.options)}</li>`).join("")}</ol>`,
    );
    state.olist = [];
  }
}

function flushQuote(state: BlockState): void {
  if (state.quote.length) {
    state.html.push(
      `<blockquote><p>${state.quote
        .map((line) => inline(line, state.options))
        .join("<br />")}</p></blockquote>`,
    );
    state.quote = [];
  }
}

function flushTable(state: BlockState): void {
  if (state.table.length) {
    state.html.push(renderTable(state.table, state.options));
    state.table = [];
  }
}

function renderTable(lines: string[], options: RenderOptions): string {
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
    ? `<thead><tr>${header.map((cell) => `<th>${inline(cell, options)}</th>`).join("")}</tr></thead>`
    : "";
  const body = bodyRows
    .map(
      (row) =>
        `<tr>${row.map((cell) => `<td>${inline(cell, options)}</td>`).join("")}</tr>`,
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

function inline(text: string, options: RenderOptions): string {
  // Code spans are lifted out first so their contents are never restyled.
  const codes: string[] = [];
  const lifted = text.replace(
    /(?<!`)`([^`\n]+)`(?!`)/g,
    (_whole, code: string) => {
      codes.push(`<code>${code}</code>`);
      return `\uE000${codes.length - 1}\uE001`;
    },
  );
  return lifted
    .replace(
      /!\[((?:\\.|[^\\\]])*)\]\(([^)\s]*)\)/g,
      (_whole, alt: string, src: string) => {
        const safe = safeUrl(src);
        if (!safe) {
          return unescapeMarkdown(alt);
        }
        if (isUnresolvedMedia(safe)) {
          return missingMediaHtml(unescapeMarkdown(alt));
        }
        return imageHtml(safe, unescapeMarkdown(alt), options);
      },
    )
    .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
    .replace(
      /(^|[\s(])\*([^*\s](?:[^*]*[^*\s])?)\*(?=[\s.,;:!?)]|$)/g,
      "$1<em>$2</em>",
    )
    .replace(
      /\uE000(\d+)\uE001/g,
      (_whole, index: string) => codes[Number(index)] ?? "",
    );
}

/**
 * A stored screenshot, rendered at the width the column actually shows and
 * left at its original resolution only when the reader asks to see it full
 * size. `width`/`height` carry the intrinsic aspect so the box is reserved
 * before any bytes arrive — an image that arrives into an unreserved box
 * pushes every paragraph below it down the page as it loads.
 *
 * Sizes come from the server; a body whose revision predates that measurement
 * still renders, just without a reserved box.
 */
function imageHtml(url: string, alt: string, options: RenderOptions): string {
  const label = attr(alt);
  if (!isResizable(url)) {
    return `<img alt="${label}" src="${attr(url)}" />`;
  }

  const size = options.images?.get(url);
  const widths = DERIVATIVE_WIDTHS.filter(
    (width) => !size || width < size.width,
  );
  const display =
    widths.find((width) => width >= RENDERED_WIDTH) ?? widths.at(-1);
  const attributes = [
    `alt="${label}"`,
    `src="${attr(display ? derivative(url, display) : url)}"`,
  ];
  if (widths.length) {
    const srcset = widths
      .map((width) => `${derivative(url, width)} ${width}w`)
      .join(", ");
    attributes.push(`srcset="${attr(srcset)}"`);
    attributes.push(
      `sizes="(max-width: ${RENDERED_WIDTH}px) 100vw, ${RENDERED_WIDTH}px"`,
    );
  }
  if (size) {
    attributes.push(`width="${size.width}"`, `height="${size.height}"`);
  }

  // Deliberately no loading/decoding hints and no wrapping control here.
  // Angular's HTML sanitiser runs over anything bound with [innerHTML] and
  // keeps only an allowlist: alt, src, srcset, sizes, width and height survive;
  // `loading`, `decoding` and a <button> wrapper are all silently discarded.
  // MarkdownMediaDirective adds them to the real DOM after render instead.
  return `<img ${attributes.join(" ")} />`;
}

/**
 * Bodies generated before the builder stopped guessing URLs point unstored
 * media at `./_images/<slug>/<file>`, which resolves against `<base href="/">`
 * to a path no route serves. Recognising it here fixes those stored revisions
 * without a migration; new bodies carry a clio-missing-media fence instead.
 */
function isUnresolvedMedia(url: string): boolean {
  return url.startsWith("./_images/") || url.startsWith("/_images/");
}

/**
 * `label` has already been through the escape-first pass, so it is inert HTML
 * text by the time it arrives here; only the attribute copy needs its quotes
 * neutralised. Escaping it a second time would surface `&amp;lt;` to readers.
 */
function missingMediaHtml(label: string): string {
  return (
    `<span class="missing-media glass flat" role="img"` +
    ` aria-label="Screenshot not available: ${attr(label)}">` +
    `<span aria-hidden="true">Screenshot not available</span>` +
    `<small aria-hidden="true">${label}</small></span>`
  );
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
  if (language === "clio-missing-media") return missingMediaBlock(data);
  return standardsBlock(data);
}

function missingMediaBlock(data: Record<string, unknown>): ArticleBlock | null {
  const filename = typeof data["filename"] === "string" ? data["filename"] : "";
  const label = typeof data["label"] === "string" ? data["label"] : "";
  if (!filename && !label) return null;
  return { kind: "missing-media", filename, label };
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
