import type { ArticleSummary } from "../models";

/**
 * Retrieval for the assistant: pick the handful of published articles most
 * likely to answer a question, then cut each one down to the passages that
 * mention it. The on-device model has a small context window and no
 * knowledge of this knowledge base, so what it is handed here is the whole
 * of what it can say.
 *
 * Everything in this file is pure so the ranking can be tested without a
 * browser, a model, or the network.
 */

/** Words that carry no signal in a how-do-I question. */
const STOPWORDS = new Set([
  "a",
  "an",
  "and",
  "any",
  "are",
  "as",
  "at",
  "be",
  "but",
  "by",
  "can",
  "do",
  "does",
  "doing",
  "for",
  "from",
  "get",
  "getting",
  "how",
  "i",
  "if",
  "in",
  "into",
  "is",
  "it",
  "its",
  "me",
  "my",
  "of",
  "on",
  "or",
  "our",
  "so",
  "some",
  "that",
  "the",
  "their",
  "them",
  "then",
  "there",
  "these",
  "they",
  "this",
  "to",
  "up",
  "was",
  "we",
  "what",
  "when",
  "where",
  "which",
  "who",
  "why",
  "will",
  "with",
  "you",
  "your",
]);

const FIELD_WEIGHTS = { title: 6, tags: 4, category: 3, slug: 2 } as const;
/** A long article should not outrank a precise title on repetition alone. */
const BODY_HITS_PER_TERM = 3;

export interface RetrievedArticle {
  article: ArticleSummary;
  /** Article body, when it has already been fetched. */
  body: string | null;
}

export function tokenize(text: string): string[] {
  return text
    .toLowerCase()
    .split(/[^a-z0-9]+/)
    .filter((token) => token.length > 1);
}

/** Question words minus the noise, deduplicated, in the order typed. */
export function queryTerms(query: string): string[] {
  const seen = new Set<string>();
  for (const token of tokenize(query)) {
    if (!STOPWORDS.has(token)) {
      seen.add(singular(token));
    }
  }
  return [...seen];
}

/** Cheap stemming: plurals are the only ending worth collapsing here. */
function singular(token: string): string {
  return token.length > 3 && token.endsWith("s") && !token.endsWith("ss")
    ? token.slice(0, -1)
    : token;
}

function hits(text: string, term: string): number {
  let count = 0;
  for (const token of tokenize(text)) {
    const word = singular(token);
    if (word === term || (term.length >= 4 && word.startsWith(term))) {
      count += 1;
    }
  }
  return count;
}

/** How well one article answers the terms, before its body is available. */
export function scoreSummary(
  article: ArticleSummary,
  terms: readonly string[],
): number {
  if (terms.length === 0) {
    return 0;
  }
  const tags = (article.tags ?? []).join(" ");
  let score = 0;
  for (const term of terms) {
    score += FIELD_WEIGHTS.title * Math.min(hits(article.title, term), 2);
    score += FIELD_WEIGHTS.tags * Math.min(hits(tags, term), 2);
    score += FIELD_WEIGHTS.category * Math.min(hits(article.category, term), 1);
    score += FIELD_WEIGHTS.slug * Math.min(hits(article.slug, term), 1);
  }
  // Reward covering the whole question over hammering one word of it.
  const covered = terms.filter(
    (term) =>
      hits(
        `${article.title} ${article.category} ${article.slug} ${tags}`,
        term,
      ) > 0,
  ).length;
  return score * (1 + covered / terms.length);
}

/** Add the body to a score once it has been fetched. */
export function scoreWithBody(
  article: ArticleSummary,
  body: string | null,
  terms: readonly string[],
): number {
  const base = scoreSummary(article, terms);
  if (!body) {
    return base;
  }
  const text = stripMarkdown(body);
  let score = base;
  for (const term of terms) {
    score += Math.min(hits(text, term), BODY_HITS_PER_TERM);
  }
  return score;
}

/** The best candidates for a question, most relevant first. */
export function rankArticles(
  articles: readonly ArticleSummary[],
  query: string,
  limit: number,
): ArticleSummary[] {
  const terms = queryTerms(query);
  if (terms.length === 0) {
    return [];
  }
  return articles
    .map((article) => ({ article, score: scoreSummary(article, terms) }))
    .filter((row) => row.score > 0)
    .sort(
      (a, b) =>
        b.score - a.score || a.article.title.localeCompare(b.article.title),
    )
    .slice(0, limit)
    .map((row) => row.article);
}

/** Re-rank candidates once their bodies are in hand, dropping the weakest. */
export function rankWithBodies(
  candidates: readonly RetrievedArticle[],
  query: string,
  limit: number,
): RetrievedArticle[] {
  const terms = queryTerms(query);
  return candidates
    .map((row) => ({
      row,
      score: scoreWithBody(row.article, row.body, terms),
    }))
    .sort((a, b) => b.score - a.score)
    .slice(0, limit)
    .map((entry) => entry.row);
}

/** Markdown down to the prose a model should read: no syntax, no media. */
export function stripMarkdown(body: string): string {
  return body
    .replace(/```[\s\S]*?```/g, " ")
    .replace(/!\[[^\]]*\]\([^)]*\)/g, " ")
    .replace(/\[([^\]]*)\]\([^)]*\)/g, "$1")
    .replace(/<[^>]+>/g, " ")
    .replace(/^[>\s]*[#>*-]+\s*/gm, "")
    .replace(/[*_`]/g, "")
    .replace(/[ \t]+/g, " ");
}

/**
 * The paragraphs of an article that actually mention the question, so a
 * long walkthrough contributes its relevant steps rather than its opening.
 */
export function bestPassages(
  body: string,
  terms: readonly string[],
  maxChars = 700,
): string {
  const paragraphs = stripMarkdown(body)
    .split(/\n\s*\n/)
    .map((block) => block.trim().replace(/\s*\n\s*/g, " "))
    .filter((block) => block.length > 0);
  if (paragraphs.length === 0) {
    return "";
  }
  const scored = paragraphs.map((text, index) => ({
    text,
    index,
    score: terms.reduce((sum, term) => sum + Math.min(hits(text, term), 2), 0),
  }));
  const best = scored
    .filter((entry) => entry.score > 0)
    .sort((a, b) => b.score - a.score || a.index - b.index);
  // Nothing matched: the opening paragraphs still say what the article is.
  const chosen = (best.length > 0 ? best : scored)
    .slice(0, 3)
    .sort((a, b) => a.index - b.index);
  let out = "";
  for (const entry of chosen) {
    if (out.length >= maxChars) {
      break;
    }
    out += `${out ? " " : ""}${entry.text.slice(0, maxChars - out.length)}`;
  }
  return out.length < maxChars ? out : `${out.trimEnd()}…`;
}

/** The grounding block handed to the model with each question. */
export function buildContext(
  sources: readonly RetrievedArticle[],
  query: string,
): string {
  const terms = queryTerms(query);
  return sources
    .map((source, index) => {
      const head = `[${index + 1}] "${source.article.title}" (${source.article.category})`;
      const passage = source.body ? bestPassages(source.body, terms) : "";
      return passage ? `${head}\n${passage}` : head;
    })
    .join("\n\n");
}

/** Fallback when nothing matches: the shelf, so the model can point at it. */
export function catalogContext(
  articles: readonly ArticleSummary[],
  limit = 12,
): string {
  return articles
    .slice(0, limit)
    .map((article) => `- "${article.title}" (${article.category})`)
    .join("\n");
}

/** Which of the offered articles the answer actually named. */
export function citedArticles(
  answer: string,
  sources: readonly ArticleSummary[],
): ArticleSummary[] {
  const text = answer.toLowerCase();
  return sources.filter((article) =>
    text.includes(article.title.toLowerCase()),
  );
}
