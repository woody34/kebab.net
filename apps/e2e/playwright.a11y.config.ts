import { defineConfig, devices } from "@playwright/test";
import base from "./playwright.config.ts";

/**
 * Accessibility gate, kept out of the capture config so `npm run capture`
 * still enumerates exactly the seed plus the how-to specs.
 *
 * Three projects, because the failures differ: the light palette is where
 * tinted chips lose contrast, and 320px is where reflow puts small text on
 * those chips.
 */
export default defineConfig({
  ...base,
  testDir: "./a11y",
  outputDir: "./test-results-a11y",
  timeout: 120_000,
  projects: [
    { name: "seed", testMatch: /seed\.setup\.ts/, testDir: "./specs" },
    {
      name: "dark",
      dependencies: ["seed"],
      use: { ...devices["Desktop Chrome"], colorScheme: "dark" },
    },
    {
      name: "light",
      dependencies: ["seed"],
      use: { ...devices["Desktop Chrome"], colorScheme: "light" },
    },
    {
      name: "narrow",
      dependencies: ["seed"],
      testMatch: /a11y\.spec\.ts/,
      use: {
        ...devices["Desktop Chrome"],
        colorScheme: "light",
        viewport: { width: 320, height: 800 },
      },
    },
  ],
});
