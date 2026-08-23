import { mkdirSync } from "node:fs";
import { dirname } from "node:path";
import type { Page } from "@playwright/test";
import { hidePointer, showPointer } from "./humanize.ts";

const STABILIZE_CSS = `
*, *::before, *::after {
  animation: none !important;
  transition: none !important;
  caret-color: transparent !important;
}
.unread-dot { visibility: hidden !important; }
[data-kebab-pointer="ripple"] {
  animation: kebab-pointer-ripple 0.4s ease-out forwards !important;
}
`;

/** Wait for fonts and freeze motion so PNG bytes are usable in a how-to. */
export async function stabilize(page: Page): Promise<void> {
  await page.evaluate(async (css) => {
    await document.fonts.ready;
    if (!document.getElementById("kebab-docs-stabilize")) {
      const style = document.createElement("style");
      style.id = "kebab-docs-stabilize";
      style.textContent = css;
      document.head.append(style);
    }
  }, STABILIZE_CSS);
}

export async function captureScreenshot(
  page: Page,
  dest: string,
  fullPage = false,
): Promise<void> {
  await hidePointer(page);
  try {
    await stabilize(page);
    mkdirSync(dirname(dest), { recursive: true });
    await page.screenshot({
      path: dest,
      type: "png",
      fullPage,
      animations: "disabled",
      caret: "hide",
      scale: "device",
    });
  } finally {
    await showPointer(page);
  }
}
