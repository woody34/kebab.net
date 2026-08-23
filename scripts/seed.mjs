#!/usr/bin/env node
/**
 * Seeds a running kebab API with helper fixtures: one sample published
 * article and one in-review article so the reader listing and Review queue
 * are not empty. Getting Started how-tos are not JSON — they are captured
 * by `moon run kebab:docs-capture`. Default storage is in-memory, so re-run
 * this after restarting the API. Requires moon run kebab:dev-api (or
 * kebab:dev) first.
 *
 * Tokens follow the API: a non-empty process environment variable wins,
 * then apps/kebab/.env, then .env.example, then the built-in defaults.
 */
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
const exampleEnv = loadDotEnvFile(join(kebabRoot, ".env.example"));
const localEnv = loadDotEnvFile(join(kebabRoot, ".env"));

const api = setting("KEBAB_API_URL", "http://127.0.0.1:3000");
const ingest = setting("KEBAB_INGEST_TOKEN", "dev-ingest-token");
const publish = setting("KEBAB_PUBLISH_TOKEN", "dev-publish-token");
const reviewer = setting("KEBAB_REVIEWER_TOKEN", "dev-reviewer");

const API = api.value.replace(/\/$/, "");
const INGEST = ingest.value;
const PUBLISH = publish.value;
const REVIEWER = reviewer.value;

const articlesDir = join(kebabRoot, "scripts", "articles");
const publishedArticles = loadJsonDir(join(articlesDir, "published"));
const queuedArticles = loadJsonDir(join(articlesDir, "queued"));

async function main() {
  await requireApi();
  console.log(`Seeding ${API} (ingest token from ${ingest.source})`);

  for (const article of publishedArticles) {
    const live = await ingestArticle(article);
    await ensurePublished(article, live);
    await verify(article.slug);
  }

  for (const article of queuedArticles) {
    const queued = await ingestArticle(article);
    console.log(
      queued.deduped
        ? `In review (already queued): ${article.title}`
        : `In review: ${article.title}`,
    );
  }

  console.log("");
  console.log("Seeded. Sign in at http://localhost:4200/login");
  console.log("  published sample →  Knowledge Base / Credentialing");
  console.log("  in review        →  rae@kebab.local / reviewer → Review");
  console.log("  Getting Started  →  moon run kebab:docs-capture");
}

async function requireApi() {
  let response;
  try {
    response = await fetch(`${API}/api/health`);
  } catch (error) {
    fail(
      `Cannot reach ${API} (${error.cause?.message ?? error.message}). Start the API first:\n  moon run kebab:dev-api`,
    );
  }
  if (!response.ok) {
    fail(`GET /api/health returned ${response.status}. Is kebab running at ${API}?`);
  }
}

async function ingestArticle(steps) {
  const body = await send("POST", "/api/ingest", steps, INGEST, ingest.source);
  if (body.error) {
    fail(`Ingest ${steps.slug}: ${body.error}`);
  }
  return body;
}

async function ensurePublished(article, outcome) {
  const existing = await send(
    "GET",
    `/api/kb/articles/${article.slug}`,
    null,
    REVIEWER,
    reviewer.source,
  );
  if (!existing.error) {
    console.log(`Published (already live): ${article.title}`);
    return;
  }

  const approved = await send(
    "POST",
    `/api/articles/${outcome.articleId}/approve`,
    { revisionId: outcome.revisionId },
    REVIEWER,
    reviewer.source,
  );
  if (approved.error) {
    fail(`Approve ${article.slug}: ${approved.error}`);
  }

  const publishedBody = await send(
    "POST",
    "/api/publish",
    { articleId: outcome.articleId, revisionId: outcome.revisionId },
    PUBLISH,
    publish.source,
  );
  if (publishedBody.error) {
    fail(`Publish ${article.slug}: ${publishedBody.error}`);
  }
  console.log(`Published: ${article.title}`);
}

async function verify(slug) {
  const body = await send(
    "POST",
    "/api/verification",
    { runId: `kebab-seed-${slug}`, results: [{ slug, outcome: "passed" }] },
    INGEST,
    ingest.source,
  );
  if (body.error) {
    fail(`Verification ${slug}: ${body.error}`);
  }
}

async function send(method, path, body, token, tokenSource) {
  const response = await fetch(`${API}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${token}`,
      ...(body ? { "Content-Type": "application/json" } : {}),
    },
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await response.text();
  let parsed = {};
  if (text) {
    try {
      parsed = JSON.parse(text);
    } catch {
      fail(`${method} ${path} returned non-JSON (${response.status}): ${text.slice(0, 200)}`);
    }
  }
  if (!response.ok) {
    const detail = parsed.error ?? `HTTP ${response.status}`;
    if (response.status === 401 || response.status === 503) {
      return { error: `${detail}\n${tokenMismatchHint(path, response.status, tokenSource)}` };
    }
    return { error: detail };
  }
  return parsed;
}

function tokenMismatchHint(path, status, tokenSource) {
  const lines = [
    `Seed presented a token loaded from ${tokenSource} to ${API}${path}.`,
    "The API and seed must share KEBAB_INGEST_TOKEN / KEBAB_PUBLISH_TOKEN (and the reviewer bearer).",
  ];
  if (status === 503) {
    lines.push(
      "503 means that machine token is unset on the API. Copy .env.example to .env and restart kebab:dev-api.",
    );
  } else {
    lines.push(
      "401 means the presented token does not match the running API. Restart kebab:dev-api after editing .env so it reloads the file.",
      "A non-empty exported KEBAB_INGEST_TOKEN in the shell wins over .env; unset a stale one.",
    );
  }
  return lines.join("\n");
}

function setting(name, fallback) {
  if (present(process.env[name])) {
    return { value: process.env[name], source: `process env (${name})` };
  }
  if (present(localEnv[name])) {
    return { value: localEnv[name], source: ".env" };
  }
  if (present(exampleEnv[name])) {
    return { value: exampleEnv[name], source: ".env.example" };
  }
  return { value: fallback, source: "built-in default" };
}

function present(value) {
  return value != null && value !== "";
}

function loadJsonDir(dir) {
  if (!existsSync(dir)) {
    fail(`Missing seed articles directory: ${dir}`);
  }
  const files = readdirSync(dir)
    .filter((name) => name.endsWith(".json"))
    .sort();
  if (files.length === 0) {
    fail(`No .json articles in ${dir}`);
  }
  return files.map((name) => {
    const path = join(dir, name);
    try {
      return JSON.parse(readFileSync(path, "utf8"));
    } catch (error) {
      fail(`Cannot parse ${path}: ${error.message}`);
    }
  });
}

function loadDotEnvFile(path) {
  if (!existsSync(path)) {
    return {};
  }
  return parseDotEnv(readFileSync(path, "utf8"));
}

// Same rules as Program.ParseDotEnv: skip blanks and # comments, split on
// the first '=', strip surrounding quotes, fail on a malformed line.
function parseDotEnv(text) {
  const values = {};
  for (const raw of text.split(/\r?\n/)) {
    const trimmed = raw.trim();
    if (trimmed.length === 0 || trimmed.startsWith("#")) {
      continue;
    }
    const eq = trimmed.indexOf("=");
    if (eq === -1) {
      fail(`Malformed .env line: ${trimmed}`);
    }
    const key = trimmed.slice(0, eq).trim();
    values[key] = stripQuotes(trimmed.slice(eq + 1).trim());
  }
  return values;
}

function stripQuotes(value) {
  return value.replace(/^'+/, "").replace(/'+$/, "").replace(/^"+/, "").replace(/"+$/, "");
}

function fail(message) {
  console.error(message);
  process.exit(1);
}

await main();
