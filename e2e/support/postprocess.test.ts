import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync, readFileSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { attachVideo } from "./postprocess.ts";

test("attachVideo leaves screenshot-only manifests without a video field", () => {
  const dir = mkdtempSync(join(tmpdir(), "kebab-post-"));
  try {
    const manifest = attachVideo(
      {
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
            label: "Sign in",
            screenshotFilename: "01.png",
            narration: "Open the knowledge base.",
            startMs: 0,
          },
        ],
      },
      dir,
      null,
    );
    assert.equal(manifest.video, undefined);
    assert.match(readFileSync(join(dir, "access-the-knowledge-base.vtt"), "utf8"), /WEBVTT/);
    assert.match(
      readFileSync(join(dir, "access-the-knowledge-base.scenes.json"), "utf8"),
      /lower-third/,
    );
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
