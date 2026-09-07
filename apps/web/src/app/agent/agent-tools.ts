import type { ArticleRef, ArticleSummary } from "../models";

/** What a tool hands back to the agent: text blocks, MCP style. */
export interface ToolResult {
  content: { type: "text"; text: string }[];
  isError?: boolean;
}

export function text(message: string): ToolResult {
  return { content: [{ type: "text", text: message }] };
}

/** Structured results go out as pretty JSON so the agent can read fields. */
export function json(value: unknown): ToolResult {
  return text(JSON.stringify(value, null, 2));
}

export function fail(message: string): ToolResult {
  return { content: [{ type: "text", text: message }], isError: true };
}

/** One line of what a tool did, for the activity log in Settings. */
export function summarize(result: unknown): string {
  if (!result || typeof result !== "object") {
    return String(result ?? "");
  }
  const blocks = (result as ToolResult).content;
  const first = Array.isArray(blocks) ? blocks[0]?.text : undefined;
  const line = (first ?? "").split("\n")[0] ?? "";
  return line.length > 90 ? `${line.slice(0, 87)}…` : line;
}

export interface StepHeading {
  number: number;
  label: string;
}

/** Generated bodies title each step `Step 3: Label`; anything else is not a step. */
export function parseStep(heading: string): StepHeading | null {
  const match = /^\s*Step\s+(\d+)\s*[:.]\s*(.+?)\s*$/i.exec(heading);
  if (!match) {
    return null;
  }
  return { number: Number(match[1]), label: match[2] ?? "" };
}

/**
 * Resolve what an agent called an article. Slugs match exactly; otherwise
 * a title match wins when it is unambiguous, preferring an exact title.
 */
export function findArticle<T extends ArticleRef>(
  articles: readonly T[],
  ref: string,
): T | null {
  const needle = ref.trim().toLowerCase();
  if (!needle) {
    return null;
  }
  const bySlug = articles.find((a) => a.slug.toLowerCase() === needle);
  if (bySlug) {
    return bySlug;
  }
  const exact = articles.find((a) => a.title.toLowerCase() === needle);
  if (exact) {
    return exact;
  }
  const partial = articles.filter((a) =>
    a.title.toLowerCase().includes(needle),
  );
  return partial.length === 1 ? (partial[0] ?? null) : null;
}

/** Categories are matched case-insensitively, whole or unique prefix. */
export function findCategory(
  categories: readonly string[],
  name: string,
): string | null {
  const needle = name.trim().toLowerCase();
  if (!needle) {
    return null;
  }
  const exact = categories.find((c) => c.toLowerCase() === needle);
  if (exact) {
    return exact;
  }
  const partial = categories.filter((c) => c.toLowerCase().startsWith(needle));
  return partial.length === 1 ? (partial[0] ?? null) : null;
}

export type Theme = "light" | "dark" | "system";

export function normalizeTheme(mode: string): Theme | null {
  const value = mode.trim().toLowerCase();
  if (value === "light" || value === "dark" || value === "system") {
    return value;
  }
  if (value === "auto" || value === "default") {
    return "system";
  }
  return null;
}

/** The fields of an article an agent needs; nothing internal. */
export function describeArticle(article: ArticleSummary): {
  slug: string;
  title: string;
  category: string;
  version: string | null;
  publishedAt: string | null;
  stale: boolean;
} {
  return {
    slug: article.slug,
    title: article.title,
    category: article.category,
    version: article.version ?? null,
    publishedAt: article.publishedAt ?? null,
    stale: article.stale,
  };
}

export const ACCESS_KEY = "kebab.agent-access";

interface StorageLike {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
}

/** Agent access is off until the user turns it on, per browser. */
export function readAccess(storage: StorageLike | null | undefined): boolean {
  try {
    return storage?.getItem(ACCESS_KEY) === "on";
  } catch {
    return false;
  }
}

export function writeAccess(
  storage: StorageLike | null | undefined,
  on: boolean,
): void {
  try {
    storage?.setItem(ACCESS_KEY, on ? "on" : "off");
  } catch {
    // Private mode or blocked storage: the choice lasts for this page only.
  }
}
