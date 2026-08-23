import type { Locator, Page } from "@playwright/test";
import { expect } from "@playwright/test";
import { type DocsAccount } from "./env.ts";
import { human } from "./humanize.ts";

export type Account = DocsAccount;

export async function signIn(page: Page, account: Account): Promise<void> {
  await page.goto("/login");
  await page.getByRole("heading", { name: "Sign in" }).waitFor();
  await fillCredentials(page, account);
  await submitLogin(page, account);
}

/** Drive the one-way Angular `[value]` inputs so the screenshot shows typed credentials. */
export async function fillCredentials(page: Page, account: Account): Promise<void> {
  await human.fill(page.locator('input[name="email"]'), account.email);
  await human.fill(page.locator('input[name="password"]'), account.password);
  await expect(page.locator('input[name="email"]')).toHaveValue(account.email);
}

/**
 * Prefer a Development account row: those passwords come from GET /api/auth/demo
 * and therefore match the running API's KEBAB_DEV_TOKENS. Playwright fill() on
 * `[value]` + `(input)` often leaves the password signal empty, which is why
 * submit was posting rhea@/rae@ with a blank password.
 */
export async function submitLogin(page: Page, account: Account): Promise<void> {
  const demo = demoAccountButton(page, account);
  try {
    await demo.waitFor({ state: "visible", timeout: 10_000 });
    await human.click(demo);
  } catch {
    await human.click(page.getByRole("button", { name: "Sign in", exact: true }));
  }
  await waitUntilSignedIn(page);
}

export function demoAccountButton(page: Page, account: Account | string): Locator {
  const needles =
    typeof account === "string"
      ? [account]
      : [account.email, account.name, `(${account.role})`, account.token];
  const pattern = needles
    .filter((value) => value.length > 0)
    .map(escapeRegex)
    .join("|");
  return page.getByRole("button", { name: new RegExp(pattern) });
}

function escapeRegex(value: string): string {
  return value.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

export async function waitUntilSignedIn(page: Page): Promise<void> {
  try {
    // Angular signs in with history navigation. waitForURL defaults to
    // waitUntil: "load", which never fires on a same-document route change.
    await expect
      .poll(() => new URL(page.url()).pathname.replace(/\/+$/, "") || "/", {
        timeout: 15_000,
      })
      .not.toBe("/login");
  } catch (cause) {
    const alert = page.getByRole("alert");
    const message = (await alert.isVisible()) ? (await alert.innerText()).trim() : "";
    throw new Error(
      message
        ? `Sign-in failed: ${message}`
        : `Sign-in did not leave /login. ${cause instanceof Error ? cause.message : cause}`,
    );
  }
}
