/**
 * Small language models often ignore the request for one step per line and
 * run "1. Do this. 2. Do that." through a paragraph. Break such runs onto
 * their own lines so the Markdown pass renders a real numbered list.
 *
 * Only a run that starts at 1 and counts up is touched, so a year, a price,
 * or "version 2." in prose is left alone.
 */
export function normalizeSteps(text: string): string {
  return text
    .split("\n")
    .map((line) => breakInlineSteps(line))
    .join("\n");
}

function breakInlineSteps(line: string): string {
  const marker = /(^|\s)(\d{1,2})[.)]\s+(?=\S)/g;
  const hits: { index: number; number: number; length: number }[] = [];
  let match: RegExpExecArray | null;
  while ((match = marker.exec(line))) {
    hits.push({
      index: match.index + (match[1] ?? "").length,
      number: Number(match[2]),
      length: match[0].length - (match[1] ?? "").length,
    });
  }
  const run: typeof hits = [];
  for (const hit of hits) {
    if (hit.number === run.length + 1) {
      run.push(hit);
    } else if (run.length >= 2) {
      break;
    } else {
      run.length = 0;
      if (hit.number === 1) run.push(hit);
    }
  }
  if (run.length < 2 || (run[0]?.index ?? 0) === 0) {
    return line;
  }
  const parts: string[] = [];
  let cursor = 0;
  for (const hit of run) {
    parts.push(line.slice(cursor, hit.index).trimEnd());
    cursor = hit.index;
  }
  parts.push(line.slice(cursor));
  return parts.filter((part) => part.length > 0).join("\n");
}

const QUESTION_WORDS =
  /^(how|what|where|when|why|which|who|can|could|should|do|does|is|are|will|would)\b/i;

/**
 * Speech recognizers return lower-case text with no punctuation. Give it a
 * capital, drop a spoken "question mark", and end a question with one.
 */
export function tidyTranscript(raw: string): string {
  let text = raw
    .replace(/\s+/g, " ")
    .replace(/\s*\b(question mark|full stop|period)\b\s*$/i, "")
    .trim();
  if (!text) {
    return "";
  }
  text = text.charAt(0).toUpperCase() + text.slice(1);
  if (!/[.?!]$/.test(text)) {
    text += QUESTION_WORDS.test(text) ? "?" : "";
  }
  return text;
}

const NEGATION = String.raw`(?:do(?:es)?\s*(?:n['’]t|not)|did\s*(?:n['’]t|not)|don['’]t|doesn['’]t|(?:is|are|was)\s*(?:n['’]t|not)|isn['’]t|aren['’]t)`;
const SOURCES = String.raw`(?:articles?|knowledge base|documentation|guides?|sources?)`;
const COVER = String.raw`(?:cover|covers|address|addresses|mention|mentions|explain|explains|answer|answers|describe|describes|discuss|discusses)`;

/**
 * Phrases a grounded model uses to say the question is outside the
 * knowledge base. Only negations aimed at the sources count: "the articles
 * do not cover X", "this isn't covered", "no article about", "couldn't
 * find". A step that says "it does not include drafts" is not a gap.
 */
const UNCOVERED = new RegExp(
  [
    String.raw`\b${SOURCES}\s+${NEGATION}\s+(?:\w+\s+){0,2}?${COVER}\b`,
    String.raw`\bnone of (?:the |these )?(?:articles?|sources?)\s+(?:\w+\s+){0,2}?${COVER}\b`,
    String.raw`\b(?:${NEGATION}|not)\s+(?:covered|addressed|documented)\b`,
    String.raw`\bno\s+(?:article|articles|documentation|guide|information)\b`,
    String.raw`\b(?:couldn['’]t|cannot|can['’]t|unable to|did not|didn['’]t)\s+find\b`,
    String.raw`\boutside\s+(?:of\s+)?(?:the\s+)?(?:knowledge base|articles|scope)\b`,
  ].join("|"),
  "i",
);

/**
 * Whether an answer amounts to "the knowledge base does not cover this":
 * either retrieval found nothing to ground it in, or the model said so.
 */
export function looksUncovered(answer: string, groundedCount: number): boolean {
  if (groundedCount === 0) {
    return true;
  }
  return UNCOVERED.test(answer.replace(/\s+/g, " "));
}
