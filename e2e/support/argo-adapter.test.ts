import { test } from "node:test";
import assert from "node:assert/strict";
import { execFileSync } from "node:child_process";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import {
  ADAPTER_VERSION,
  TTS_MODEL,
  TTS_VOICE,
  polishCapture,
  silentTtsEngine,
} from "./argo-adapter.ts";
import { rawVideoName } from "./media-names.ts";
import { ingestZipEntries } from "./postprocess.ts";

function hasFfmpeg(): boolean {
  try {
    execFileSync("ffmpeg", ["-version"], { stdio: "pipe" });
    return true;
  } catch {
    return false;
  }
}

test("polishCapture fails closed when the raw WebM is missing", async () => {
  const dir = mkdtempSync(join(tmpdir(), "kebab-argo-missing-"));
  try {
    writeFileSync(
      join(dir, "steps.json"),
      JSON.stringify({
        title: "Fixture",
        audience: "Everyone",
        slug: "fixture-walkthrough",
        category: "Getting Started",
        version: "1.0",
        lastReviewed: "2026-08-23",
        overview: "A fixture.",
        sourceRunId: "test",
        steps: [
          {
            id: "one",
            label: "One",
            screenshotFilename: "01.png",
            narration: "One.",
            startMs: 0,
          },
        ],
      }),
    );
    await assert.rejects(
      () => polishCapture(dir, { overlays: false }),
      /refusing to ingest an unpolished walkthrough/,
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("polishCapture writes a narrated mp4, vtt, provenance, and retimed chapters", async (t) => {
  if (!hasFfmpeg()) {
    t.skip("ffmpeg is required for the Argo export fixture");
    return;
  }

  const dir = mkdtempSync(join(tmpdir(), "kebab-argo-"));
  const workRoot = mkdtempSync(join(tmpdir(), "kebab-argo-work-"));
  const png = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3]);
  try {
    const slug = "fixture-walkthrough";
    writeFileSync(join(dir, "01.png"), png);
    writeFileSync(join(dir, "02.png"), png);
    writeFileSync(
      join(dir, "steps.json"),
      JSON.stringify({
        title: "Fixture walkthrough",
        audience: "Everyone",
        slug,
        category: "Getting Started",
        version: "1.0",
        lastReviewed: "2026-08-23",
        overview: "A fixture.",
        sourceRunId: "test",
        steps: [
          {
            id: "one",
            label: "One",
            screenshotFilename: "01.png",
            narration: "This is the first step.",
            startMs: 200,
          },
          {
            id: "two",
            label: "Two",
            screenshotFilename: "02.png",
            narration: "This is the second step.",
            startMs: 600,
          },
        ],
      }),
    );
    execFileSync(
      "ffmpeg",
      [
        "-y",
        "-f",
        "lavfi",
        "-i",
        "color=c=navy:s=640x360:r=30",
        "-t",
        "2",
        "-c:v",
        "libvpx",
        "-b:v",
        "200k",
        "-an",
        join(dir, rawVideoName(slug)),
      ],
      { stdio: "pipe" },
    );

    const polished = await polishCapture(dir, {
      ttsEngine: await silentTtsEngine(800),
      overlays: false,
      workRoot,
    });

    assert.equal(polished.video?.narrated, true);
    assert.equal(polished.video?.filename, `${slug}.mp4`);
    assert.equal(polished.video?.captionsFilename, `${slug}.vtt`);
    assert.equal(polished.video?.captionsLanguage, "en-US");
    const provenance = polished.video?.provenance as Record<string, string>;
    assert.equal(provenance.adapterVersion, ADAPTER_VERSION);
    assert.equal(provenance.argoVersion, "0.38.1");
    assert.equal(provenance.ttsEngine, "kokoro");
    assert.equal(provenance.ttsModel, TTS_MODEL);
    assert.equal(provenance.voice, TTS_VOICE);
    assert.equal(provenance.sourceFilename, rawVideoName(slug));
    assert.match(provenance.sourceSha256, /^[a-f0-9]{64}$/);
    assert.equal(polished.steps[0].startMs, 200);
    assert.equal(polished.steps[1].startMs, 1100);
    assert.match(readFileSync(join(dir, `${slug}.vtt`), "utf8"), /WEBVTT/);
    assert.ok(readFileSync(join(dir, `${slug}.mp4`)).byteLength > 0);
    assert.deepEqual(readFileSync(join(dir, "01.png")), png);
    assert.deepEqual(readFileSync(join(dir, "02.png")), png);

    const names = ingestZipEntries(polished, dir).map((entry) => entry.name);
    assert.ok(names.includes(`${slug}.mp4`));
    assert.ok(names.includes(`${slug}.vtt`));
    assert.ok(!names.includes(rawVideoName(slug)));
  } finally {
    rmSync(dir, { recursive: true, force: true });
    rmSync(workRoot, { recursive: true, force: true });
  }
});
