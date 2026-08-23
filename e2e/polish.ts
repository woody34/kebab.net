import { spawnSync } from "node:child_process";
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { ingestZip, publishNewRevision, verifySlug, waitForApi } from "./support/api.ts";
import { assertIngestable, polishCapture } from "./support/argo-adapter.ts";
import { polishChildCrashHint, shouldPolishIngest, shouldPublish } from "./support/env.ts";
import { ensureFfmpegOnPath } from "./support/ffmpeg.ts";
import { rawVideoName } from "./support/media-names.ts";
import { writeIngestZip } from "./support/postprocess.ts";

const e2eRoot = dirname(fileURLToPath(import.meta.url));
const outputRoot = process.env.SHOT_DIR ?? join(e2eRoot, "output");
const self = fileURLToPath(import.meta.url);

async function main(): Promise<void> {
  const slugArg = flag("slug");
  if (slugArg) {
    await polishOne(slugArg);
    return;
  }

  ensureFfmpegOnPath();
  const slugs = discoverCaptures();
  if (slugs.length === 0) {
    throw new Error(`No captured articles under ${outputRoot}`);
  }

  const failed: string[] = [];
  const polished: string[] = [];
  for (const slug of slugs) {
    console.log(`Polishing ${slug}…`);
    const result = spawnSync(
      process.execPath,
      [...process.execArgv, self, `--slug=${slug}`],
      { stdio: "inherit", env: process.env },
    );
    if (result.status === 0) {
      polished.push(slug);
      continue;
    }
    failed.push(slug);
    const why =
      result.signal != null
        ? `signal ${result.signal}`
        : `exit ${result.status ?? "unknown"}`;
    console.error(`  polish failed for ${slug} (${why})`);
    const hint = polishChildCrashHint(result.signal);
    if (hint != null) {
      console.error(hint);
    }
  }

  if (polished.length > 0 && shouldPolishIngest()) {
    await ingestPolished(polished);
  } else if (polished.length > 0) {
    console.log(`Wrote ${polished.length} zip(s) under ${outputRoot} (ingest disabled)`);
  }

  if (failed.length > 0) {
    throw new Error(`Argo polish failed for: ${failed.join(", ")}`);
  }
}

async function polishOne(slug: string): Promise<void> {
  ensureFfmpegOnPath();
  const shotDir = join(outputRoot, slug);
  if (!existsSync(join(shotDir, "steps.json"))) {
    throw new Error(`Capture is missing steps.json in ${shotDir}`);
  }
  if (!existsSync(join(shotDir, rawVideoName(slug)))) {
    throw new Error(
      `${slug} has steps.json but no ${rawVideoName(slug)}; refusing to ingest an unpolished walkthrough`,
    );
  }
  const manifest = await polishCapture(shotDir);
  const zipPath = join(outputRoot, `${slug}.zip`);
  const zip = writeIngestZip(manifest, shotDir, zipPath);
  assertIngestable(manifest, zip.byteLength);
  console.log(`  wrote ${zipPath} (${zip.byteLength} bytes)`);
}

async function ingestPolished(slugs: string[]): Promise<void> {
  await waitForApi();
  for (const slug of slugs) {
    const zipPath = join(outputRoot, `${slug}.zip`);
    const zip = readFileSync(zipPath);
    const outcome = await ingestZip(zip);
    console.log(`  ingested ${outcome.slug ?? slug} (${outcome.articleId})`);
    if (shouldPublish()) {
      await publishNewRevision(outcome);
      await verifySlug(slug);
      console.log(`  published ${slug}`);
    }
  }
}

function discoverCaptures(): string[] {
  if (!existsSync(outputRoot)) {
    throw new Error(`No capture output at ${outputRoot}. Run the Playwright capture first.`);
  }
  return readdirSync(outputRoot)
    .filter((name) => {
      const dir = join(outputRoot, name);
      return statSync(dir).isDirectory() && existsSync(join(dir, "steps.json"));
    })
    .sort();
}

function flag(name: string): string | undefined {
  const prefix = `--${name}=`;
  const match = process.argv.find((arg) => arg.startsWith(prefix));
  return match?.slice(prefix.length);
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
});
