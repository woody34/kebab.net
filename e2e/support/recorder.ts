import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test as base, type Page, type TestInfo, type Video } from "@playwright/test";
import { installPointer } from "./humanize.ts";
import { captureScreenshot } from "./polish.ts";
import {
  attachVideo,
  type ArticleManifest,
  type ArticleStep,
} from "./postprocess.ts";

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
    // Hold so the walkthrough video (and Argo scene timing) is not a blur.
    await new Promise((resolve) => setTimeout(resolve, 800));
  }

  /**
   * Close the page so Playwright finishes the WebM, then persist the raw
   * capture. Argo polish + ingest run after the suite, outside this timeout.
   */
  async finalize(video: Video | null): Promise<string | null> {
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
    const stepsPath = join(this.shotDir, "steps.json");
    writeFileSync(stepsPath, `${JSON.stringify(this.manifest, null, 2)}\n`, "utf8");
    await this.testInfo.attach("steps.json", {
      body: readFileSync(stepsPath),
      contentType: "application/json",
    });
    return stepsPath;
  }
}

type DocsFixtures = {
  docs: {
    begin: (meta: ArticleMeta) => Promise<StepRecorder>;
  };
};

export const test = base.extend<DocsFixtures>({
  docs: async ({ page }, use, testInfo) => {
    await installPointer(page);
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
        await recorder.finalize(video);
      } catch (error) {
        if (passed) {
          throw error;
        }
      }
    }
  },
});

export { expect } from "@playwright/test";
