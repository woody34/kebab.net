#!/usr/bin/env node
/**
 * Seeds a running kebab API with one published article and one in-review
 * article. Default storage is in-memory, so re-run this after restarting
 * the API. Requires moon run kebab:dev-api (or kebab:dev) first.
 */
const API = (process.env.KEBAB_API_URL ?? "http://127.0.0.1:3000").replace(/\/$/, "");
const INGEST = process.env.KEBAB_INGEST_TOKEN ?? "dev-ingest-token";
const PUBLISH = process.env.KEBAB_PUBLISH_TOKEN ?? "dev-publish-token";
const REVIEWER = process.env.KEBAB_REVIEWER_TOKEN ?? "dev-reviewer";

const published = {
  title: "Review and approve a pending document request",
  audience: "Credentialing staff",
  slug: "review-and-approve-a-pending-document-request",
  category: "Credentialing",
  version: "4",
  lastReviewed: "2026-08-12",
  overview:
    "Watch a pending document request reviewed and approved for a Medical Staff member.",
  prerequisites: [
    "You are able to manage credentialing documents for the correct facility",
    "Read-only views do not show approval actions.",
  ],
  whatsNext: "After approval, the document is filed on the provider profile.",
  sourceRunId: "kebab-seed-published-v1",
  steps: [
    {
      label: "Open Document Requests",
      screenshotFilename: "01-document-requests.png",
      caption:
        "From the facility dashboard, open Credentialing and select Document Requests.",
    },
    {
      label: "Review the submitted document",
      screenshotFilename: "02-review-panel.png",
      caption:
        "Select a pending row to open the side-by-side review of the uploaded file and request details.",
    },
    {
      label: "Approve or reject",
      screenshotFilename: "03-approve.png",
      caption:
        "Choose Approve to file the document, or Reject with a note to return it.",
    },
  ],
};

const inReview = {
  title: "Add a Comments field to a log template",
  audience: "Logs administrators",
  slug: "add-a-comments-field-to-a-log-template",
  category: "Logs",
  version: "1.13",
  lastReviewed: "2026-08-20",
  overview: "Add a free-text Comments field to an existing log template.",
  prerequisites: ["Access to Logs → Templates"],
  sourceRunId: "kebab-seed-review-v1",
  steps: [
    {
      label: "Open the template",
      screenshotFilename: "01-template.png",
      caption: "Select the log template you want to change.",
    },
    {
      label: "Add the Comments field",
      screenshotFilename: "02-add-field.png",
      caption: "Choose Add field, pick Comments, and save the template.",
    },
  ],
};

async function main() {
  await requireApi();

  const live = await ingest(published);
  await ensurePublished(live);
  await verify(published.slug);

  const queued = await ingest(inReview);
  console.log(
    queued.deduped
      ? `In review (already queued): ${inReview.title}`
      : `In review: ${inReview.title}`,
  );

  console.log("");
  console.log("Seeded. Sign in at http://localhost:4200/login");
  console.log("  published  →  Knowledge Base / Credentialing");
  console.log("  in review  →  rae@kebab.local / reviewer → Review");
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

async function ingest(steps) {
  const body = await send("POST", "/api/ingest", steps, INGEST);
  if (body.error) {
    fail(`Ingest ${steps.slug}: ${body.error}`);
  }
  return body;
}

async function ensurePublished(outcome) {
  const existing = await send("GET", `/api/kb/articles/${published.slug}`, null, REVIEWER);
  if (!existing.error) {
    console.log(`Published (already live): ${published.title}`);
    return;
  }

  const approved = await send(
    "POST",
    `/api/articles/${outcome.articleId}/approve`,
    { revisionId: outcome.revisionId },
    REVIEWER,
  );
  if (approved.error) {
    fail(`Approve ${published.slug}: ${approved.error}`);
  }

  const publishedBody = await send(
    "POST",
    "/api/publish",
    { articleId: outcome.articleId, revisionId: outcome.revisionId },
    PUBLISH,
  );
  if (publishedBody.error) {
    fail(`Publish ${published.slug}: ${publishedBody.error}`);
  }
  console.log(`Published: ${published.title}`);
}

async function verify(slug) {
  const body = await send(
    "POST",
    "/api/verification",
    { runId: "kebab-seed", results: [{ slug, outcome: "passed" }] },
    INGEST,
  );
  if (body.error) {
    fail(`Verification ${slug}: ${body.error}`);
  }
}

async function send(method, path, body, token) {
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
    return { error: parsed.error ?? `HTTP ${response.status}` };
  }
  return parsed;
}

function fail(message) {
  console.error(message);
  process.exit(1);
}

await main();
