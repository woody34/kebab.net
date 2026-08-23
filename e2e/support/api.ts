import { readFileSync } from "node:fs";
import { join } from "node:path";
import {
  apiUrl,
  ingestToken,
  kebabRootDir,
  publishToken,
  reviewerToken,
} from "./env.ts";

export interface IngestOutcome {
  articleId: string;
  slug?: string;
  revisionId: string;
  created?: boolean;
  deduped?: boolean;
  noChange?: boolean;
  unresolvedRelatedSlugs?: string[];
}

export async function waitForApi(timeoutMs = 60_000): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  let last = "not contacted";
  while (Date.now() < deadline) {
    try {
      const response = await fetch(`${apiUrl}/api/health`);
      if (response.ok) {
        return;
      }
      last = `HTTP ${response.status}`;
    } catch (error) {
      last = error instanceof Error ? error.message : String(error);
    }
    await new Promise((resolve) => setTimeout(resolve, 400));
  }
  throw new Error(apiUnreachableMessage(apiUrl, last));
}

export function apiUnreachableMessage(url: string, last: string): string {
  return (
    `kebab API not reachable at ${url} (${last}). ` +
    `Playwright stops the API it started when capture ends. ` +
    `Leave \`moon run kebab:dev\` running, or use \`moon run kebab:docs-capture\`, which holds the API through polish.`
  );
}

export async function api(
  method: string,
  path: string,
  body: unknown,
  token: string,
): Promise<{ ok: boolean; status: number; json: Record<string, unknown> }> {
  const response = await fetch(`${apiUrl}${path}`, {
    method,
    headers: {
      Authorization: `Bearer ${token}`,
      ...(body ? { "Content-Type": "application/json" } : {}),
    },
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await response.text();
  let json: Record<string, unknown> = {};
  if (text) {
    try {
      json = JSON.parse(text) as Record<string, unknown>;
    } catch {
      json = { error: text.slice(0, 200) };
    }
  }
  return { ok: response.ok, status: response.status, json };
}

export async function ingestJson(article: unknown): Promise<IngestOutcome> {
  const result = await api("POST", "/api/ingest", article, ingestToken);
  if (!result.ok) {
    throw new Error(
      `Ingest failed (${result.status}): ${String(result.json.error ?? result.status)}`,
    );
  }
  return asOutcome(result.json);
}

export async function ingestZip(bytes: Buffer): Promise<IngestOutcome> {
  const response = await fetch(`${apiUrl}/api/ingest`, {
    method: "POST",
    headers: {
      Authorization: `Bearer ${ingestToken}`,
      "Content-Type": "application/zip",
    },
    body: new Uint8Array(bytes),
  });
  const text = await response.text();
  let json: Record<string, unknown> = {};
  if (text) {
    try {
      json = JSON.parse(text) as Record<string, unknown>;
    } catch {
      json = { error: text.slice(0, 400) };
    }
  }
  if (!response.ok) {
    throw new Error(
      `Ingest zip failed (${response.status}): ${String(json.error ?? text.slice(0, 400))}`,
    );
  }
  return asOutcome(json);
}

/**
 * Approve and publish a newly ingested revision. Replays of the same capture
 * (deduped / noChange) are left alone — including when a previous published
 * revision already exists for the slug.
 */
export async function publishNewRevision(outcome: IngestOutcome): Promise<void> {
  if (outcome.deduped || outcome.noChange) {
    return;
  }
  const approved = await api(
    "POST",
    `/api/articles/${outcome.articleId}/approve`,
    { revisionId: outcome.revisionId },
    reviewerToken,
  );
  if (!approved.ok) {
    throw new Error(
      `Approve ${outcome.slug ?? outcome.articleId}: ${String(approved.json.error)}`,
    );
  }
  const published = await api(
    "POST",
    "/api/publish",
    { articleId: outcome.articleId, revisionId: outcome.revisionId },
    publishToken,
  );
  if (!published.ok) {
    throw new Error(
      `Publish ${outcome.slug ?? outcome.articleId}: ${String(published.json.error)}`,
    );
  }
}

export async function verifySlug(slug: string, runId?: string) {
  const result = await api(
    "POST",
    "/api/verification",
    { runId: runId ?? `kebab-docs-${slug}`, results: [{ slug, outcome: "passed" }] },
    ingestToken,
  );
  if (!result.ok) {
    throw new Error(`Verification ${slug}: ${String(result.json.error)}`);
  }
}

export function loadSample(kind: "published" | "queued", filename: string) {
  return JSON.parse(
    readFileSync(
      join(kebabRootDir, "scripts", "articles", kind, filename),
      "utf8",
    ),
  ) as Record<string, unknown>;
}

function asOutcome(json: Record<string, unknown>): IngestOutcome {
  const articleId = String(json.articleId ?? "");
  const revisionId = String(json.revisionId ?? "");
  if (!articleId || !revisionId) {
    throw new Error(
      `Ingest response missing articleId/revisionId: ${JSON.stringify(json)}`,
    );
  }
  return {
    articleId,
    revisionId,
    slug: json.slug != null ? String(json.slug) : undefined,
    created: json.created === true,
    deduped: json.deduped === true,
    noChange: json.noChange === true,
    unresolvedRelatedSlugs: Array.isArray(json.unresolvedRelatedSlugs)
      ? json.unresolvedRelatedSlugs.map(String)
      : undefined,
  };
}
