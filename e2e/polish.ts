import { existsSync, readdirSync, statSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { ingestZip, publishNewRevision, verifySlug, waitForApi } from "./support/api.ts";
import { assertIngestable, polishCapture } from "./support/argo-adapter.ts";
import { shouldPolishIngest, shouldPublish } from "./support/env.ts";
import { ensureFfmpegOnPath } from "./support/ffmpeg.ts";
import { rawVideoName } from "./support/media-names.ts";
import { writeIngestZip } from "./support/postprocess.ts";

const e2eRoot = dirname(fileURLToPath(import.meta.url));
const outputRoot = process.env.SHOT_DIR ?? join(e2eRoot, "output");

async function main(): Promise<void> {
  ensureFfmpegOnPath();
  if (!existsSync(outputRoot)) {
    throw new Error(`No capture output at ${outputRoot}. Run the Playwright capture first.`);
  }

  const slugs = readdirSync(outputRoot).filter((name) => {
    const dir = join(outputRoot, name);
    return statSync(dir).isDirectory() && existsSync(join(dir, "steps.json"));
  });
  if (slugs.length === 0) {
    throw new Error(`No captured articles under ${outputRoot}`);
  }

  const ingest = shouldPolishIngest();
  if (ingest) {
    await waitForApi();
  }

  for (const slug of slugs) {
    const shotDir = join(outputRoot, slug);
    if (!existsSync(join(shotDir, rawVideoName(slug)))) {
      throw new Error(
        `${slug} has steps.json but no ${rawVideoName(slug)}; refusing to ingest an unpolished walkthrough`,
      );
    }
    console.log(`Polishing ${slug}…`);
    const manifest = await polishCapture(shotDir);
    const zipPath = join(outputRoot, `${slug}.zip`);
    const zip = writeIngestZip(manifest, shotDir, zipPath);
    assertIngestable(manifest, zip.byteLength);
    console.log(`  wrote ${zipPath} (${zip.byteLength} bytes)`);

    if (!ingest) {
      continue;
    }
    const outcome = await ingestZip(zip);
    console.log(`  ingested ${outcome.slug ?? slug} (${outcome.articleId})`);
    if (shouldPublish()) {
      await publishNewRevision(outcome);
      await verifySlug(manifest.slug);
      console.log(`  published ${manifest.slug}`);
    }
  }
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
});
