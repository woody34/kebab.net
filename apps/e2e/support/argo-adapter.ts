import { createHash } from "node:crypto";
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { basename, dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import {
  buildOverlayPngsForImport,
  generateVtt,
  getVideoDurationMs,
  importVideo,
} from "@argo-video/cli";
import {
  assertSingleOnnxRuntime,
  loadArgoInternals,
  pinnedArgoVersion,
  type ArgoInternals,
} from "./argo-runtime.ts";
import { isUnsupportedTtsDeviceError, ttsDevice } from "./env.ts";
import { ensureFfmpegOnPath } from "./ffmpeg.ts";
import { captionsName, polishedVideoName, rawVideoName } from "./media-names.ts";
import type { ArticleManifest, ArticleStep } from "./postprocess.ts";
import {
  freezeHolds,
  retimeSteps,
  scenesFromSteps,
  sceneTexts,
  schedulePlacements,
  timingFromSteps,
  withFreezePosts,
} from "./scenes.ts";

export const ADAPTER_VERSION = "1.0.0";
export const TTS_ENGINE = "kokoro";
export const TTS_MODEL = "kokoro-v1.0";
export const TTS_VOICE = "af_heart";
export const OUTPUT_WIDTH = 1440;
export const OUTPUT_HEIGHT = 900;

const e2eRoot = join(dirname(fileURLToPath(import.meta.url)), "..");

const MAX_ENTRY_BYTES = 64 * 1024 * 1024;
const MAX_ZIP_BYTES = 100 * 1024 * 1024;

export interface PolishOptions {
  ttsEngine?: unknown;
  overlays?: boolean;
  workRoot?: string;
}

export { captionsName, polishedVideoName, rawVideoName } from "./media-names.ts";

export function sourceSha256(path: string): string {
  return createHash("sha256").update(readFileSync(path)).digest("hex");
}

export function narratedVideo(manifest: ArticleManifest, rawPath: string) {
  const slug = manifest.slug;
  return {
    filename: polishedVideoName(slug),
    caption: `Walkthrough of ${manifest.title}.`,
    narrated: true as const,
    captionsFilename: captionsName(slug),
    captionsLanguage: "en-US",
    captionsLabel: "English",
    provenance: {
      adapterVersion: ADAPTER_VERSION,
      argoVersion: pinnedArgoVersion(),
      ttsEngine: TTS_ENGINE,
      ttsModel: TTS_MODEL,
      voice: TTS_VOICE,
      sourceFilename: basename(rawPath),
      sourceSha256: sourceSha256(rawPath),
    },
  };
}

export async function silentTtsEngine(durationMs: number): Promise<unknown> {
  const internals = await loadArgoInternals();
  return {
    async generate(text: string) {
      if (!text.trim()) {
        throw new Error("TTS text must not be empty");
      }
      const sampleRate = 24_000;
      const numSamples = Math.round((durationMs / 1000) * sampleRate);
      const samples = new Float32Array(numSamples);
      for (let i = 0; i < numSamples; i++) {
        samples[i] = 0.08 * Math.sin((2 * Math.PI * 220 * i) / sampleRate);
      }
      return internals.createWavBuffer(samples, sampleRate);
    },
  };
}

/**
 * Run Argo TTS, freeze/hold, overlay composite, and H.264 export against a
 * finished Playwright capture. Screenshot PNG bytes are not rewritten.
 * Throws if any stage fails — callers must not ingest the raw WebM as the
 * polished walkthrough.
 */
export async function polishCapture(
  shotDir: string,
  options: PolishOptions = {},
): Promise<ArticleManifest> {
  const stepsPath = join(shotDir, "steps.json");
  if (!existsSync(stepsPath)) {
    throw new Error(`Capture is missing steps.json in ${shotDir}`);
  }
  const manifest = JSON.parse(readFileSync(stepsPath, "utf8")) as ArticleManifest;
  const slug = manifest.slug;
  if (!/^[a-zA-Z0-9][a-zA-Z0-9_-]*$/.test(slug)) {
    throw new Error(`Slug "${slug}" is not a valid Argo demo name`);
  }

  const rawPath = join(shotDir, rawVideoName(slug));
  if (!existsSync(rawPath)) {
    throw new Error(`Capture is missing ${rawVideoName(slug)}; refusing to ingest an unpolished walkthrough`);
  }

  ensureFfmpegOnPath();

  const started = Date.now();
  const internals = await loadArgoInternals();
  const engine = options.ttsEngine ?? (await defaultKokoroEngine());
  const workRoot = options.workRoot ?? join(e2eRoot, ".argo-work");
  mkdirSync(join(workRoot, "demos"), { recursive: true });
  mkdirSync(join(workRoot, ".argo"), { recursive: true });

  const imported = await importVideo({
    videoPath: rawPath,
    demo: slug,
    demosDir: "demos",
    cwd: workRoot,
    force: true,
  });
  const videoDurationMs = imported.durationMs || getVideoDurationMs(join(workRoot, ".argo", slug, "video.webm"));
  if (videoDurationMs <= 0) {
    throw new Error(`Could not probe duration for ${rawPath}`);
  }

  const scenes = scenesFromSteps(manifest.steps, TTS_VOICE);
  const timing = timingFromSteps(manifest.steps);
  const manifestPath = join(workRoot, "demos", `${slug}.scenes.json`);
  writeFileSync(manifestPath, `${JSON.stringify(scenes, null, 2)}\n`, "utf8");
  writeFileSync(
    join(workRoot, ".argo", slug, ".timing.json"),
    `${JSON.stringify(timing, null, 2)}\n`,
    "utf8",
  );

  process.env.ARGO_USE_GPU = "0";
  const clips = await internals.generateClips({
    manifestPath,
    demoName: slug,
    engine,
    projectRoot: workRoot,
    defaults: { voice: TTS_VOICE, speed: 1 },
  });
  if (clips.length !== manifest.steps.length) {
    throw new Error(
      `TTS produced ${clips.length} clip(s) for ${manifest.steps.length} step(s); every step needs narration`,
    );
  }

  const clipDurations = Object.fromEntries(clips.map((clip) => [clip.scene, clip.durationMs]));
  const placements = schedulePlacements(manifest.steps, clipDurations);
  if (placements.length !== manifest.steps.length) {
    throw new Error("Aligned timeline is missing a scene");
  }

  const holds = freezeHolds(manifest.steps, placements, videoDurationMs);
  writeFileSync(
    manifestPath,
    `${JSON.stringify(withFreezePosts(scenes, holds.specs), null, 2)}\n`,
    "utf8",
  );
  writeFileSync(
    join(shotDir, `${slug}.scenes.json`),
    `${JSON.stringify(withFreezePosts(scenes, holds.specs), null, 2)}\n`,
    "utf8",
  );

  const wav = mixAlignedWav(internals, timing, clips, videoDurationMs);
  writeFileSync(join(workRoot, ".argo", slug, "narration-aligned.wav"), wav);

  let overlayPngs: unknown;
  if (options.overlays !== false) {
    overlayPngs = await buildOverlayPngsForImport({
      argoDir: join(workRoot, ".argo"),
      demoName: slug,
      manifestPath,
      placements,
      videoWidth: OUTPUT_WIDTH,
      videoHeight: OUTPUT_HEIGHT,
      deviceScaleFactor: 1,
    });
  }

  const mp4Name = polishedVideoName(slug);
  const mp4Path = join(shotDir, mp4Name);
  await internals.exportVideo({
    demoName: slug,
    argoDir: join(workRoot, ".argo"),
    outputDir: shotDir,
    preset: "fast",
    crf: 20,
    fps: 30,
    outputWidth: OUTPUT_WIDTH,
    outputHeight: OUTPUT_HEIGHT,
    deviceScaleFactor: 1,
    placements,
    totalDurationMs: videoDurationMs,
    freezeSpecs: holds.resolved.length > 0 ? holds.resolved : undefined,
    overlayPngs,
    loudnorm: true,
    encoder: "cpu",
    encoderDefault: "cpu",
  });
  if (!existsSync(mp4Path)) {
    throw new Error(`Argo export did not write ${mp4Name}`);
  }
  const mp4Size = readFileSync(mp4Path).byteLength;
  if (mp4Size > MAX_ENTRY_BYTES) {
    throw new Error(`${mp4Name} is ${mp4Size} bytes; ingest refuses files larger than ${MAX_ENTRY_BYTES}`);
  }

  const vtt = generateVtt(placements, sceneTexts(manifest.steps));
  writeFileSync(join(shotDir, captionsName(slug)), vtt, "utf8");

  const retimed: ArticleStep[] = retimeSteps(manifest.steps, placements);
  const polished: ArticleManifest = {
    ...manifest,
    steps: retimed,
    video: narratedVideo(manifest, rawPath),
  };
  writeFileSync(join(shotDir, "steps.json"), `${JSON.stringify(polished, null, 2)}\n`, "utf8");

  const report = {
    slug,
    polished: true,
    adapterVersion: ADAPTER_VERSION,
    argoVersion: pinnedArgoVersion(),
    ttsEngine: TTS_ENGINE,
    ttsModel: TTS_MODEL,
    voice: TTS_VOICE,
    sourceFilename: rawVideoName(slug),
    sourceSha256: sourceSha256(rawPath),
    videoDurationMs,
    renderMs: Date.now() - started,
    mp4Bytes: mp4Size,
    freezeHolds: holds.specs,
    scenes: placements,
  };
  writeFileSync(join(shotDir, `${slug}.postprocess.json`), `${JSON.stringify(report, null, 2)}\n`, "utf8");

  return polished;
}

export function assertIngestable(manifest: ArticleManifest, zipBytes: number): void {
  const video = manifest.video;
  if (!video || video.narrated !== true) {
    throw new Error("Polished capture is missing narrated video metadata; refusing ingest");
  }
  if (zipBytes > MAX_ZIP_BYTES) {
    throw new Error(`Ingest zip is ${zipBytes} bytes; kebab caps the request at ${MAX_ZIP_BYTES}`);
  }
}

type KokoroEngineLike = {
  getTTS?: () => Promise<unknown>;
};

async function defaultKokoroEngine(): Promise<unknown> {
  assertSingleOnnxRuntime();
  const { engines } = await import("@argo-video/cli");
  const device = ttsDevice();
  console.log(`  Kokoro TTS device: ${device}`);
  const primary = engines.kokoro({ device }) as KokoroEngineLike;
  if (device === "cpu") {
    return primary;
  }
  try {
    await primary.getTTS?.();
    return primary;
  } catch (cause) {
    if (!isUnsupportedTtsDeviceError(cause)) {
      throw cause;
    }
    console.warn(
      `  Kokoro rejected device "${device}" (Node only supports cpu). Retrying with cpu.`,
    );
    return engines.kokoro({ device: "cpu" });
  }
}

function mixAlignedWav(
  internals: ArgoInternals,
  timing: Record<string, number>,
  clips: Array<{ scene: string; clipPath: string; durationMs: number }>,
  videoDurationMs: number,
): Buffer {
  const loaded = clips.map((clip) => {
    const wavBuf = readFileSync(clip.clipPath);
    const header = internals.parseWavHeader(wavBuf);
    const sampleCount = header.dataSize / 4;
    const samples = new Float32Array(sampleCount);
    for (let i = 0; i < sampleCount && header.dataOffset + i * 4 + 3 < wavBuf.length; i++) {
      samples[i] = wavBuf.readFloatLE(header.dataOffset + i * 4);
    }
    return { scene: clip.scene, durationMs: header.durationMs, samples };
  });
  const aligned = internals.alignClips(timing, loaded, videoDurationMs);
  return internals.createWavBuffer(aligned.samples, 24_000);
}

