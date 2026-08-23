import { execFileSync } from "node:child_process";
import { copyFileSync, existsSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { cuesFromSteps, webvtt } from "./vtt.ts";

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

export function transcodeVideo(rawPath: string, mp4Path: string): boolean {
  if (!existsSync(rawPath) || !hasFfmpeg()) {
    return false;
  }
  try {
    execFileSync(
      "ffmpeg",
      [
        "-y",
        "-i",
        rawPath,
        "-vf",
        "fps=30,scale=1440:900:flags=lanczos:force_original_aspect_ratio=decrease,pad=1440:900:(ow-iw)/2:(oh-ih)/2,format=yuv420p",
        "-c:v",
        "libx264",
        "-preset",
        "fast",
        "-crf",
        "20",
        "-movflags",
        "+faststart",
        "-an",
        mp4Path,
      ],
      { stdio: "pipe" },
    );
    return existsSync(mp4Path);
  } catch {
    return false;
  }
}

export function writeCaptions(manifest: ArticleManifest, dest: string): void {
  const cues = cuesFromSteps(manifest.steps);
  if (cues.length === 0) {
    return;
  }
  writeFileSync(dest, webvtt(cues), "utf8");
}

/**
 * Copy the raw Playwright WebM, transcode to MP4 when ffmpeg is present, and
 * write a VTT of spoken captions. The VTT stays a diagnostic sidecar until a
 * narrated Argo pass can supply TTS provenance — kebab refuses captions
 * metadata unless `video.narrated` is true.
 *
 * Screenshot bytes are not rewritten here (Clio's Argo adapter leaves PNGs
 * alone; polish happens at capture time).
 */
export function attachVideo(
  manifest: ArticleManifest,
  shotDir: string,
  rawVideoPath: string | null,
): ArticleManifest {
  const slug = manifest.slug;
  writeCaptions(manifest, join(shotDir, `${slug}.vtt`));
  writeArgoScenes(manifest, join(shotDir, `${slug}.scenes.json`));

  if (!rawVideoPath || !existsSync(rawVideoPath)) {
    writeReport(shotDir, slug, {
      transcoded: false,
      reason: "no raw video",
    });
    return manifest;
  }

  const rawName = `${slug}.raw.webm`;
  copyFileSync(rawVideoPath, join(shotDir, rawName));
  const mp4Name = `${slug}.mp4`;
  const transcoded = transcodeVideo(rawVideoPath, join(shotDir, mp4Name));
  writeReport(shotDir, slug, {
    transcoded,
    ffmpeg: hasFfmpeg(),
    durationSec: probeDuration(transcoded ? join(shotDir, mp4Name) : rawVideoPath),
  });
  return {
    ...manifest,
    video: {
      filename: transcoded ? mp4Name : rawName,
      caption: `Walkthrough of ${manifest.title}.`,
    },
  };
}

function writeArgoScenes(manifest: ArticleManifest, dest: string): void {
  const scenes = manifest.steps.map((step, index) => ({
    scene: step.id ?? `step-${index + 1}`,
    text: (step.narration ?? step.caption ?? step.label).split("\n")[0],
    overlay: {
      type: "lower-third",
      text: step.label,
      placement: "bottom-center",
      motion: "fade-in",
      autoBackground: true,
    },
  }));
  writeFileSync(dest, `${JSON.stringify(scenes, null, 2)}\n`, "utf8");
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

function probeDuration(path: string): number | null {
  if (!hasFfmpeg() || !existsSync(path)) {
    return null;
  }
  try {
    const out = execFileSync(
      "ffprobe",
      ["-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path],
      { encoding: "utf8", stdio: ["ignore", "pipe", "pipe"] },
    );
    const value = Number.parseFloat(out.trim());
    return Number.isFinite(value) ? value : null;
  } catch {
    return null;
  }
}

function hasFfmpeg(): boolean {
  try {
    execFileSync("ffmpeg", ["-version"], { stdio: "pipe" });
    return true;
  } catch {
    return false;
  }
}
