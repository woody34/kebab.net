export const OVERLAP_GAP_MS = 100;
export const FREEZE_OFFSET_MS = 1;

export interface CaptureStep {
  id?: string;
  label: string;
  screenshotFilename: string;
  caption?: string;
  narration?: string;
  startMs?: number;
}

export interface SceneCue {
  scene: string;
  text: string;
  overlay: {
    type: "lower-third";
    text: string;
    placement: "bottom-center";
    motion: "fade-in";
    autoBackground: true;
  };
  voice?: string;
  post?: Array<{ type: "freeze"; atMs: number; durationMs: number }>;
}

export interface Placement {
  scene: string;
  startMs: number;
  endMs: number;
}

export interface ResolvedFreeze {
  absoluteMs: number;
  durationMs: number;
}

export function sceneId(step: CaptureStep, index: number): string {
  return step.id ?? `step-${index + 1}`;
}

export function narrationText(step: CaptureStep): string {
  const text = (step.narration ?? "").trim();
  if (text.length === 0) {
    throw new Error(`Step "${step.label}" is missing narration for the Argo voiceover`);
  }
  return text;
}

export function requireCaptureSteps(steps: CaptureStep[]): Required<Pick<CaptureStep, "startMs">>[] & CaptureStep[] {
  if (steps.length === 0) {
    throw new Error("Capture has no steps");
  }
  const seen = new Set<string>();
  let previous = -1;
  for (let i = 0; i < steps.length; i++) {
    const step = steps[i];
    const id = sceneId(step, i);
    if (seen.has(id)) {
      throw new Error(`Duplicate scene id "${id}"`);
    }
    seen.add(id);
    if (typeof step.startMs !== "number" || !Number.isFinite(step.startMs) || step.startMs < 0) {
      throw new Error(`Step "${id}" is missing a numeric startMs`);
    }
    if (step.startMs < previous) {
      throw new Error(`Step "${id}" startMs ${step.startMs} is before the previous scene`);
    }
    previous = step.startMs;
    narrationText(step);
  }
  return steps;
}

export function scenesFromSteps(steps: CaptureStep[], voice = "af_heart"): SceneCue[] {
  return requireCaptureSteps(steps).map((step, index) => ({
    scene: sceneId(step, index),
    text: narrationText(step),
    voice,
    overlay: {
      type: "lower-third",
      text: step.label,
      placement: "bottom-center",
      motion: "fade-in",
      autoBackground: true,
    },
  }));
}

export function timingFromSteps(steps: CaptureStep[]): Record<string, number> {
  const timing: Record<string, number> = {};
  for (let i = 0; i < steps.length; i++) {
    const step = steps[i];
    timing[sceneId(step, i)] = step.startMs ?? 0;
  }
  return timing;
}

/**
 * Place TTS clips on the capture marks, pushing overlaps forward the same
 * way Argo's aligner does. The resulting startMs is the chapter clock for
 * steps.json, VTT, and overlay enable windows.
 */
export function schedulePlacements(
  steps: CaptureStep[],
  clipDurations: Record<string, number>,
): Placement[] {
  requireCaptureSteps(steps);
  const sorted = steps
    .map((step, index) => {
      const scene = sceneId(step, index);
      return {
        scene,
        startMs: step.startMs ?? 0,
        durationMs: clipDurations[scene] ?? 0,
      };
    })
    .filter((scene) => scene.durationMs > 0)
    .sort((a, b) => a.startMs - b.startMs);

  const placements: Placement[] = [];
  let previousEndMs = 0;
  for (const scene of sorted) {
    let startMs = scene.startMs;
    if (placements.length > 0 && startMs < previousEndMs) {
      startMs = previousEndMs + OVERLAP_GAP_MS;
    }
    const endMs = startMs + scene.durationMs;
    placements.push({ scene: scene.scene, startMs, endMs });
    previousEndMs = endMs;
  }
  return placements;
}

/**
 * Freeze each capture mark long enough that the exported picture matches
 * the sequential TTS timeline. `atMs` is 1ms into the scene so Argo does
 * not shift the scene's own start when it adjusts placements.
 */
export function freezeHolds(
  steps: CaptureStep[],
  placements: Placement[],
  videoDurationMs: number,
): { specs: Array<{ scene: string; atMs: number; durationMs: number }>; resolved: ResolvedFreeze[] } {
  requireCaptureSteps(steps);
  if (videoDurationMs <= 0) {
    throw new Error("Raw video duration must be greater than 0");
  }
  const byScene = new Map(placements.map((placement) => [placement.scene, placement]));
  const specs: Array<{ scene: string; atMs: number; durationMs: number }> = [];
  const resolved: ResolvedFreeze[] = [];

  for (let i = 0; i < steps.length; i++) {
    const scene = sceneId(steps[i], i);
    const placement = byScene.get(scene);
    if (!placement) {
      continue;
    }
    const captureStart = steps[i].startMs ?? 0;
    const nextCapture = i + 1 < steps.length ? (steps[i + 1].startMs ?? videoDurationMs) : videoDurationMs;
    const nativeGap = Math.max(0, nextCapture - captureStart);
    const nextPlacement = i + 1 < steps.length ? byScene.get(sceneId(steps[i + 1], i + 1)) : undefined;
    const wanted = (nextPlacement?.startMs ?? placement.endMs) - placement.startMs;
    const durationMs = Math.max(0, Math.round(wanted - nativeGap));
    if (durationMs === 0) {
      continue;
    }
    specs.push({ scene, atMs: FREEZE_OFFSET_MS, durationMs });
    resolved.push({ absoluteMs: captureStart + FREEZE_OFFSET_MS, durationMs });
  }

  resolved.sort((a, b) => a.absoluteMs - b.absoluteMs);
  return { specs, resolved };
}

export function withFreezePosts(scenes: SceneCue[], specs: Array<{ scene: string; atMs: number; durationMs: number }>): SceneCue[] {
  const byScene = new Map(specs.map((spec) => [spec.scene, spec]));
  return scenes.map((scene) => {
    const spec = byScene.get(scene.scene);
    if (!spec) {
      return scene;
    }
    return {
      ...scene,
      post: [{ type: "freeze", atMs: spec.atMs, durationMs: spec.durationMs }],
    };
  });
}

export function retimeSteps<T extends CaptureStep>(steps: T[], placements: Placement[]): T[] {
  const byScene = new Map(placements.map((placement) => [placement.scene, placement]));
  return steps.map((step, index) => {
    const placement = byScene.get(sceneId(step, index));
    if (!placement) {
      throw new Error(`Argo timeline is missing scene "${sceneId(step, index)}"`);
    }
    return { ...step, startMs: placement.startMs };
  });
}

export function sceneTexts(steps: CaptureStep[]): Record<string, string> {
  const texts: Record<string, string> = {};
  for (let i = 0; i < steps.length; i++) {
    texts[sceneId(steps[i], i)] = narrationText(steps[i]);
  }
  return texts;
}
