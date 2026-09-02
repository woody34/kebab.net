import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { attachVideo, ingestZipEntries } from "./postprocess.ts";

const sample = {
  title: "Access the knowledge base",
  audience: "Everyone",
  slug: "access-the-knowledge-base",
  category: "Getting Started",
  version: "1.0",
  lastReviewed: "2026-08-23",
  overview: "Sign in.",
  sourceRunId: "test",
  steps: [
    {
      id: "sign-in",
      label: "Sign in",
      screenshotFilename: "01.png",
      narration: "Open the knowledge base.",
      startMs: 0,
    },
  ],
};

test("attachVideo leaves screenshot-only manifests without a video field", () => {
  const dir = mkdtempSync(join(tmpdir(), "kebab-post-"));
  try {
    const manifest = attachVideo(sample, dir, null);
    assert.equal(manifest.video, undefined);
    assert.match(readFileSync(join(dir, "access-the-knowledge-base.vtt"), "utf8"), /WEBVTT/);
    assert.match(
      readFileSync(join(dir, "access-the-knowledge-base.scenes.json"), "utf8"),
      /lower-third/,
    );
    const report = JSON.parse(
      readFileSync(join(dir, "access-the-knowledge-base.postprocess.json"), "utf8"),
    ) as { polished: boolean };
    assert.equal(report.polished, false);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test("ingest zip lists captions with the polished mp4 and never the raw WebM", () => {
  const dir = mkdtempSync(join(tmpdir(), "kebab-zip-entries-"));
  try {
    writeFileSync(join(dir, "steps.json"), "{}");
    writeFileSync(join(dir, "01.png"), Buffer.from([1, 2, 3]));
    writeFileSync(join(dir, "access-the-knowledge-base.mp4"), Buffer.from([4, 5]));
    writeFileSync(join(dir, "access-the-knowledge-base.vtt"), "WEBVTT\n");
    writeFileSync(join(dir, "access-the-knowledge-base.raw.webm"), Buffer.from([9]));
    const entries = ingestZipEntries(
      {
        ...sample,
        video: {
          filename: "access-the-knowledge-base.mp4",
          narrated: true,
          captionsFilename: "access-the-knowledge-base.vtt",
        },
      },
      dir,
    );
    assert.deepEqual(
      entries.map((entry) => entry.name).sort(),
      [
        "01.png",
        "access-the-knowledge-base.mp4",
        "access-the-knowledge-base.vtt",
        "steps.json",
      ],
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
