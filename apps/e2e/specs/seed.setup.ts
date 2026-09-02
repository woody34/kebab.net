import { test as setup } from "@playwright/test";
import {
  ingestJson,
  loadSample,
  publishNewRevision,
  verifySlug,
  waitForApi,
} from "../support/api.ts";

/**
 * Sample product walks so the reader listing and review queue are not empty.
 * JSON ingest (no media) is allowed; these are fixtures, not customer how-tos.
 */
setup("seed helper articles for captures", async () => {
  await waitForApi();
  const published = loadSample(
    "published",
    "review-and-approve-a-pending-document-request.json",
  );
  const queued = loadSample(
    "queued",
    "add-a-comments-field-to-a-log-template.json",
  );
  const live = await ingestJson(published);
  await publishNewRevision(live);
  await verifySlug(String(published.slug), "kebab-docs-seed-published");
  await ingestJson(queued);
});
