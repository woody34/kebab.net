import { copyFileSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { captionsName, polishedVideoName, rawVideoName } from "./media-names.ts";
import { scenesFromSteps } from "./scenes.ts";
import { cuesFromSteps, webvtt } from "./vtt.ts";
import { zipStore, type ZipEntry } from "./zip.ts";

export interface ArticleStep {
  id?: string;
  label: string;
  screenshotFilename: string;
  caption?: string;
  narration?: string;
  startMs?: number;
}

export interface ArticleManifest {
  title: string;
  audience: string;
  slug: string;
  category: string;
  tags?: string[];
  version: string;
  lastReviewed: string;
  overview: string;
  prerequisites?: string[];
  complianceNote?: string;
  whatsNext?: string;
  sourceRunId: string;
  relatedSlugs?: string[];
  video?: Record<string, unknown>;
  steps: ArticleStep[];
}

/**
 * Copy the raw Playwright WebM and write VTT / scene sidecars. Polish
 * (TTS, freeze/hold, overlays, narrated MP4) runs after Playwright, outside
 * the test timeout. Screenshot bytes are not rewritten.
 */
export function attachVideo(
  manifest: ArticleManifest,
  shotDir: string,
  rawVideoPath: string | null,
): ArticleManifest {
  writeCaptions(manifest, join(shotDir, `${manifest.slug}.vtt`));
  writeArgoScenes(manifest, join(shotDir, `${manifest.slug}.scenes.json`));

  if (!rawVideoPath || !existsSync(rawVideoPath)) {
    writeReport(shotDir, manifest.slug, {
      polished: false,
      reason: "no raw video",
    });
    return manifest;
  }

  copyFileSync(rawVideoPath, join(shotDir, rawVideoName(manifest.slug)));
  writeReport(shotDir, manifest.slug, {
    polished: false,
    raw: rawVideoName(manifest.slug),
  });
  return manifest;
}

export function ingestZipEntries(
  manifest: ArticleManifest,
  shotDir: string,
  read: (name: string) => Buffer = (path) => readFileSync(path),
): ZipEntry[] {
  const names = new Set(["steps.json"]);
  for (const step of manifest.steps) {
    names.add(step.screenshotFilename);
  }
  const videoName = manifest.video?.filename;
  if (typeof videoName === "string") {
    names.add(videoName);
  }
  const captions = manifest.video?.captionsFilename;
  if (typeof captions === "string") {
    names.add(captions);
  }
  const forbidden = rawVideoName(manifest.slug);
  if (names.has(forbidden)) {
    throw new Error("Ingest zip must not include the raw WebM");
  }
  return [...names].map((name) => ({
    name: basename(name),
    data: read(join(shotDir, name)),
  }));
}

export function writeIngestZip(manifest: ArticleManifest, shotDir: string, dest: string): Buffer {
  const zip = zipStore(ingestZipEntries(manifest, shotDir));
  writeFileSync(dest, zip);
  return zip;
}

export function expectedPolishedNames(slug: string): { mp4: string; vtt: string; raw: string } {
  return {
    mp4: polishedVideoName(slug),
    vtt: captionsName(slug),
    raw: rawVideoName(slug),
  };
}

function writeArgoScenes(manifest: ArticleManifest, dest: string): void {
  writeFileSync(dest, `${JSON.stringify(scenesFromSteps(manifest.steps), null, 2)}\n`, "utf8");
}

function writeCaptions(manifest: ArticleManifest, dest: string): void {
  const cues = cuesFromSteps(manifest.steps);
  if (cues.length === 0) {
    return;
  }
  writeFileSync(dest, webvtt(cues), "utf8");
}

function writeReport(
  shotDir: string,
  slug: string,
  extra: Record<string, unknown>,
): void {
  writeFileSync(
    join(shotDir, `${slug}.postprocess.json`),
    `${JSON.stringify({ slug, ...extra }, null, 2)}\n`,
    "utf8",
  );
}
