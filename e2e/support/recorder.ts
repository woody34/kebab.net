import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { basename, join } from "node:path";
import { test as base, type Page, type TestInfo, type Video } from "@playwright/test";
import { ingestZip, publishNewRevision, verifySlug } from "./api.ts";
import { shouldIngest, shouldPublish } from "./env.ts";
import { captureScreenshot } from "./polish.ts";
import {
  attachVideo,
  type ArticleManifest,
  type ArticleStep,
} from "./postprocess.ts";
import { zipStore } from "./zip.ts";

export type ArticleMeta = Omit<
  ArticleManifest,
  "steps" | "video" | "sourceRunId"
> & {
  sourceRunId?: string;
};

export class StepRecorder {
  private readonly steps: ArticleStep[] = [];
  private manifest: ArticleManifest;
  readonly shotDir: string;

  constructor(
    private readonly page: Page,
    private readonly testInfo: TestInfo,
    meta: ArticleMeta,
    outputRoot: string,
    private readonly videoStartedAtMs: number,
  ) {
    this.testInfo.annotations.push({
      type: "kebab-slug",
      description: meta.slug,
    });
    this.shotDir = join(outputRoot, meta.slug);
    mkdirSync(this.shotDir, { recursive: true });
    this.manifest = {
      ...meta,
      sourceRunId:
        meta.sourceRunId ??
        `kebab-docs-${meta.slug}-${process.env.GITHUB_RUN_ID ?? this.videoStartedAtMs}`,
      steps: this.steps,
    };
  }

  async step(
    input: Omit<ArticleStep, "startMs"> & { fullPage?: boolean },
  ): Promise<void> {
    const { fullPage, ...step } = input;
    const startMs = Date.now() - this.videoStartedAtMs;
    await captureScreenshot(
      this.page,
      join(this.shotDir, step.screenshotFilename),
      fullPage === true,
    );
    this.steps.push({ ...step, startMs });
    // Hold so the walkthrough video (and Argo-style scene timing) is not a blur.
    await new Promise((resolve) => setTimeout(resolve, 800));
  }

  /**
   * Close the page so Playwright finishes the WebM, then polish + zip + ingest.
   * Must run from fixture teardown, not the spec body.
   */
  async finalize(video: Video | null, ingest: boolean): Promise<string | null> {
    if (this.steps.length === 0) {
      return null;
    }

    let rawPath: string | null = null;
    if (video) {
      try {
        rawPath = await video.path();
      } catch {
        rawPath = null;
      }
    }

    this.manifest = attachVideo(
      { ...this.manifest, steps: this.steps },
      this.shotDir,
      rawPath,
    );
    writeFileSync(
      join(this.shotDir, "steps.json"),
      `${JSON.stringify(this.manifest, null, 2)}\n`,
      "utf8",
    );

    const zip = zipStore(this.ingestEntries());
    const zipPath = join(this.shotDir, "..", `${this.manifest.slug}.zip`);
    writeFileSync(zipPath, zip);
    await this.testInfo.attach(`${this.manifest.slug}.zip`, {
      body: zip,
      contentType: "application/zip",
    });

    if (ingest) {
      const outcome = await ingestZip(zip);
      this.testInfo.annotations.push({
        type: "kebab-ingest",
        description: outcome.articleId,
      });
      if (shouldPublish()) {
        await publishNewRevision(outcome);
        await verifySlug(this.manifest.slug);
      }
    }

    return zipPath;
  }

  private ingestEntries(): { name: string; data: Buffer }[] {
    const names = new Set(["steps.json"]);
    for (const step of this.manifest.steps) {
      names.add(step.screenshotFilename);
    }
    const videoName = this.manifest.video?.filename;
    if (typeof videoName === "string") {
      names.add(videoName);
    }
    return [...names].map((name) => ({
      name: basename(name),
      data: readFileSync(join(this.shotDir, name)),
    }));
  }
}

type DocsFixtures = {
  docs: {
    begin: (meta: ArticleMeta) => Promise<StepRecorder>;
  };
};

export const test = base.extend<DocsFixtures>({
  docs: async ({ page }, use, testInfo) => {
    const videoStartedAtMs = Date.now();
    let recorder: StepRecorder | null = null;
    await use({
      begin: async (meta) => {
        const outputRoot =
          process.env.SHOT_DIR ?? join(testInfo.project.outputDir, "..", "output");
        recorder = new StepRecorder(
          page,
          testInfo,
          meta,
          outputRoot,
          videoStartedAtMs,
        );
        return recorder;
      },
    });
    const video = page.video();
    await page.close();
    const passed = testInfo.status === "passed";
    if (recorder) {
      try {
        await recorder.finalize(video, passed && shouldIngest());
      } catch (error) {
        if (passed) {
          throw error;
        }
      }
    }
  },
});

export { expect } from "@playwright/test";
