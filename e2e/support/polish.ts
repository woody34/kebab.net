import { mkdirSync } from "node:fs";
import { dirname } from "node:path";
import type { Page } from "@playwright/test";

const STABILIZE_CSS = `
*, *::before, *::after {
  animation: none !important;
  transition: none !important;
  caret-color: transparent !important;
}
.unread-dot { visibility: hidden !important; }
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
}
