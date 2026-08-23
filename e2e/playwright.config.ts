import { defineConfig, devices } from "@playwright/test";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const e2eRoot = dirname(fileURLToPath(import.meta.url));
const kebabRoot = join(e2eRoot, "..");
const apiUrl = process.env.KEBAB_API_URL ?? "http://127.0.0.1:3000";
const uiUrl = process.env.KEBAB_UI_URL ?? "http://127.0.0.1:4200";
const capturing = process.env.CAPTURE_DOCS === "1";

/**
 * Living-docs capture suite — kebab's analogue of Loki's `clio-docs-e2e`.
 *
 * Specs drive the real kebab UI with humanized pointer, typing, and
 * scroll (Bezier paths, sequential keys, wheel — same idea as Loki's
 * clio-docs-e2e). A StepRecorder writes steps.json plus numbered PNGs
 * (fonts ready, motion frozen; the capture cursor is hidden for PNGs).
 * Playwright records a raw WebM. Argo polish (TTS, freeze/hold, overlays,
 * MP4 + VTT) runs after the suite, outside this timeout, then the zip
 * POSTs to /api/ingest.
 *
 * Seed helpers (a published Credentialing walk, a Logs item in review) run
 * after webServer is up, as a setup project — Playwright's globalSetup
 * would race the API.
 */
export default defineConfig({
  testDir: "./specs",
  fullyParallel: false,
  workers: 1,
  timeout: 180_000,
  expect: { timeout: 15_000 },
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: [["list"]],
  outputDir: join(e2eRoot, "test-results"),
  use: {
    ...devices["Desktop Chrome"],
    baseURL: uiUrl,
    viewport: { width: 1440, height: 900 },
    deviceScaleFactor: 2,
    trace: "off",
    screenshot: "off",
    video: capturing
      ? { mode: "on", size: { width: 1440, height: 900 } }
      : "off",
    timezoneId: "America/Chicago",
    locale: "en-US",
  },
  projects: [
    {
      name: "seed",
      testMatch: /seed\.setup\.ts/,
      use: { video: "off" },
    },
    {
      name: "docs",
      dependencies: ["seed"],
      testMatch: /.*\.docs\.spec\.ts/,
    },
  ],
  webServer: [
    {
      command:
        "dotnet run --project src/Kebab.Api --framework net10.0 --no-launch-profile",
      cwd: kebabRoot,
      url: `${apiUrl.replace(/\/$/, "")}/api/health`,
      reuseExistingServer: true,
      timeout: 180_000,
      stdout: "pipe",
      stderr: "pipe",
      env: {
        ...process.env,
        ASPNETCORE_ENVIRONMENT: "Development",
        ASPNETCORE_URLS: apiUrl,
      },
    },
    {
      command: "npm start -- --host 127.0.0.1 --port 4200",
      cwd: join(kebabRoot, "web"),
      url: uiUrl,
      reuseExistingServer: true,
      timeout: 180_000,
      stdout: "pipe",
      stderr: "pipe",
    },
  ],
});
