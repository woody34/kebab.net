import { expect, test } from "@playwright/test";
import { accounts } from "../support/env.ts";
import { signIn } from "../support/login.ts";

/**
 * The parts of WCAG 2.1 AA that a rule engine cannot see: whether the page is
 * operable from the keyboard alone, whether focus goes somewhere sensible and
 * comes back, and whether each route names itself.
 */

test("skip link is the first tab stop and jumps to main", async ({ page }) => {
  await page.goto("/login");
  await page.keyboard.press("Tab");
  const skip = page.getByRole("link", { name: "Skip to main content" });
  await expect(skip).toBeFocused();
  await page.keyboard.press("Enter");
  await expect(page.locator("main#kb-main")).toBeFocused();
});

test("every route sets a document title that names the page", async ({
  page,
}) => {
  await page.goto("/login");
  await expect(page).toHaveTitle(/Sign in/);
  await signIn(page, accounts.reader);
  await expect(page).toHaveTitle(/Knowledge Base/);
  await page.goto("/settings");
  await expect(page).toHaveTitle(/Settings/);
  await page.goto("/articles/review-and-approve-a-pending-document-request");
  await expect(page).toHaveTitle(/Review and approve/i);
});

test("a route change is announced to a screen reader", async ({ page }) => {
  await signIn(page, accounts.reader);
  await page.goto("/settings");
  const live = page.locator("p.sr-only[role='status']");
  await expect(live).toHaveText(/Settings/, { timeout: 5_000 });
});

test("search modal traps focus and hands it back on Escape", async ({
  page,
}) => {
  await signIn(page, accounts.reader);
  await page.goto("/");
  const trigger = page.getByRole("button", { name: /Search the knowledge base/ });
  await trigger.click();
  const panel = page.locator(".panel[role='dialog']");
  await expect(panel).toBeVisible();
  await expect(panel.locator("input").first()).toBeFocused();
  for (let i = 0; i < 12; i++) {
    await page.keyboard.press("Tab");
    expect(
      await page.evaluate(() =>
        document
          .querySelector(".panel[role='dialog']")
          ?.contains(document.activeElement),
      ),
      "focus left the modal",
    ).toBe(true);
  }
  await page.keyboard.press("Escape");
  await expect(trigger).toBeFocused();
});

test("the account popover takes focus and returns it", async ({ page }) => {
  await signIn(page, accounts.reader);
  await page.goto("/");
  const avatar = page.getByRole("button", { name: "Account", exact: true });
  await avatar.click();
  await expect(page.locator(".acct-menu a").first()).toBeFocused();
  await page.keyboard.press("Escape");
  await expect(avatar).toBeFocused();
});

test("the walkthrough player is operable from the keyboard", async ({
  page,
}) => {
  await signIn(page, accounts.reader);
  await page.goto("/articles/review-and-approve-a-pending-document-request");
  const cover = page.getByRole("button", { name: /Play walkthrough/i });
  if ((await cover.count()) === 0) {
    test.skip(true, "seeded article has no walkthrough video");
  }
  await cover.focus();
  await page.keyboard.press("Enter");
  const video = page.locator("video");
  await expect(video).toHaveAttribute("controls", /.*/);
  await expect(video).toBeFocused();
  expect(
    await video.evaluate((el: HTMLVideoElement) => el.textTracks.length),
    "captions track",
  ).toBeGreaterThan(0);
});

test("the layout reflows to 320px without a horizontal scrollbar", async ({
  page,
}) => {
  await page.setViewportSize({ width: 320, height: 800 });
  await signIn(page, accounts.reader);
  await page.goto("/");
  await page.waitForLoadState("networkidle");
  const overflow = await page.evaluate(
    () =>
      document.documentElement.scrollWidth -
      document.documentElement.clientWidth,
  );
  expect(overflow, "horizontal overflow in CSS px").toBeLessThanOrEqual(1);
});
