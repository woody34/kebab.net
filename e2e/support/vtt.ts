export interface Cue {
  startMs: number;
  endMs: number;
  text: string;
}

export function webvtt(cues: Cue[]): string {
  const lines = ["WEBVTT", ""];
  for (const cue of cues) {
    lines.push(`${stamp(cue.startMs)} --> ${stamp(cue.endMs)}`);
    lines.push(cue.text.replace(/\s+/g, " ").trim());
    lines.push("");
  }
  return lines.join("\n");
}

export function cuesFromSteps(
  steps: { startMs?: number; narration?: string; caption?: string; label: string }[],
  lastHoldMs = 4000,
): Cue[] {
  const cues: Cue[] = [];
  for (let i = 0; i < steps.length; i++) {
    const step = steps[i];
    const start = step.startMs ?? 0;
    const next = steps[i + 1]?.startMs;
    const end = next != null && next > start ? next : start + lastHoldMs;
    const text = (step.narration ?? step.caption ?? step.label).trim();
    if (text) {
      cues.push({ startMs: start, endMs: end, text: firstSentence(text) });
    }
  }
  return cues;
}

function firstSentence(text: string): string {
  const line = text.split(/\n/)[0]?.trim() ?? text;
  const match = line.match(/^[^.!?]+[.!?]?/);
  return (match?.[0] ?? line).trim();
}

function stamp(ms: number): string {
  const clamped = Math.max(0, Math.round(ms));
  const hours = Math.floor(clamped / 3_600_000);
  const minutes = Math.floor((clamped % 3_600_000) / 60_000);
  const seconds = Math.floor((clamped % 60_000) / 1000);
  const milli = clamped % 1000;
  return `${pad(hours, 2)}:${pad(minutes, 2)}:${pad(seconds, 2)}.${pad(milli, 3)}`;
}

function pad(value: number, size: number): string {
  return String(value).padStart(size, "0");
}
