import { createRequire } from "node:module";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { pathToFileURL } from "node:url";

const require = createRequire(import.meta.url);

export function argoDistDir(): string {
  return dirname(require.resolve("@argo-video/cli"));
}

export function argoPackageDir(): string {
  return join(argoDistDir(), "..");
}

export function pinnedArgoVersion(): string {
  const pkg = JSON.parse(readFileSync(join(argoPackageDir(), "package.json"), "utf8")) as {
    version: string;
  };
  return pkg.version;
}

type GenerateClips = (options: {
  manifestPath: string;
  demoName: string;
  engine: unknown;
  projectRoot: string;
  defaults?: { voice?: string; speed?: number };
}) => Promise<Array<{ scene: string; clipPath: string; durationMs: number }>>;

type AlignClips = (
  timing: Record<string, number>,
  clips: Array<{ scene: string; durationMs: number; samples: Float32Array }>,
  totalDurationMs: number,
  sampleRate?: number,
) => { placements: Array<{ scene: string; startMs: number; endMs: number }>; samples: Float32Array };

type ExportVideo = (options: Record<string, unknown>) => Promise<string>;

type ParseWavHeader = (wav: Buffer) => {
  durationMs: number;
  dataSize: number;
  dataOffset: number;
};

type CreateWavBuffer = (samples: Float32Array, sampleRate?: number) => Buffer;

export interface ArgoInternals {
  generateClips: GenerateClips;
  alignClips: AlignClips;
  exportVideo: ExportVideo;
  parseWavHeader: ParseWavHeader;
  createWavBuffer: CreateWavBuffer;
}

export async function loadArgoInternals(): Promise<ArgoInternals> {
  const dist = argoDistDir();
  const load = (rel: string) => import(pathToFileURL(join(dist, rel)).href);
  const [generate, exported, align, engine] = await Promise.all([
    load("tts/generate.js"),
    load("export.js"),
    load("tts/align.js"),
    load("tts/engine.js"),
  ]);
  return {
    generateClips: generate.generateClips as GenerateClips,
    alignClips: align.alignClips as AlignClips,
    exportVideo: exported.exportVideo as ExportVideo,
    parseWavHeader: engine.parseWavHeader as ParseWavHeader,
    createWavBuffer: engine.createWavBuffer as CreateWavBuffer,
  };
}
