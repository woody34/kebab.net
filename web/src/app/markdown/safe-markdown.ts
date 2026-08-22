export interface ArticleBlock {
  kind: "html" | "video" | "notification" | "standards";
  html?: string;
  payload?: Record<string, unknown>;
}

export function parseMarkdown(source: string): ArticleBlock[] {
  const blocks: ArticleBlock[] = [];
  const fence =
    /```(clio-video|clio-notification|clio-standards)\n([\s\S]*?)```/g;
  let cursor = 0;
  let match: RegExpExecArray | null;
  while ((match = fence.exec(source))) {
    if (match.index > cursor) {
      blocks.push({
        kind: "html",
        html: renderSafe(source.slice(cursor, match.index)),
      });
    }
    const language = match[1];
    const raw = match[2] ?? "";
    try {
      const payload = JSON.parse(raw) as Record<string, unknown>;
      blocks.push({
        kind:
          language === "clio-video"
            ? "video"
            : language === "clio-notification"
              ? "notification"
              : "standards",
        payload,
      });
    } catch {
      blocks.push({ kind: "html", html: renderSafe(match[0] ?? "") });
    }
    cursor = match.index + match[0].length;
  }
  if (cursor < source.length) {
    blocks.push({ kind: "html", html: renderSafe(source.slice(cursor)) });
  }
  return blocks;
}

export function renderSafe(markdown: string): string {
  const escaped = markdown
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
  return escaped
    .replace(/^### (.+)$/gm, "<h3>$1</h3>")
    .replace(/^## (.+)$/gm, "<h2>$1</h2>")
    .replace(/^# (.+)$/gm, "<h1>$1</h1>")
    .replace(/^> (.+)$/gm, "<blockquote>$1</blockquote>")
    .replace(/!\[([^\]]*)\]\(([^)]+)\)/g, (_all, alt: string, src: string) => {
      return `<img alt="${attr(alt)}" src="${attr(src)}" />`;
    })
    .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
    .replace(/\n\n/g, "</p><p>")
    .replace(/^(?!<h|<b|<i|<p|<img)/, "<p>")
    .concat("</p>");
}

function attr(value: string): string {
  return value.replace(/"/g, "&quot;");
}
