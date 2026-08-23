import type { Locator, Page } from "@playwright/test";
import { accounts } from "./env.ts";

export type Account = (typeof accounts)[keyof typeof accounts];

export async function signIn(page: Page, account: Account): Promise<void> {
  await page.goto("/login");
  await page.getByRole("heading", { name: "Sign in" }).waitFor();
  await fillCredentials(page, account);
  await submitLogin(page, account);
}

/** Drive the one-way Angular `[value]` inputs so the screenshot shows typed credentials. */
export async function fillCredentials(page: Page, account: Account): Promise<void> {
  await setInputValue(page.locator('input[name="email"]'), account.email);
  await setInputValue(page.locator('input[name="password"]'), account.password);
}

/**
 * Prefer a Development account row: those passwords come from GET /api/auth/demo
 * and therefore match the running API's KEBAB_DEV_TOKENS. Playwright fill() on
 * `[value]` + `(input)` often leaves the password signal empty, which is why
 * submit was posting rhea@/rae@ with a blank password.
 */
export async function submitLogin(page: Page, account: Account): Promise<void> {
  const demo = demoAccountButton(page, account.email);
  try {
    await demo.waitFor({ state: "visible", timeout: 10_000 });
    await demo.click();
  } catch {
    await page.getByRole("button", { name: "Sign in", exact: true }).click();
  }
  await waitUntilSignedIn(page);
}

export function demoAccountButton(page: Page, email: string): Locator {
  const pattern = email.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  return page.getByRole("button", { name: new RegExp(pattern) });
}

export async function waitUntilSignedIn(page: Page): Promise<void> {
  try {
    await page.waitForURL((url) => !url.pathname.endsWith("/login"), {
      timeout: 15_000,
    });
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

async function setInputValue(locator: Locator, value: string): Promise<void> {
  await locator.waitFor({ state: "visible" });
  await locator.evaluate((el, next) => {
    const input = el as HTMLInputElement;
    const setter = Object.getOwnPropertyDescriptor(
      window.HTMLInputElement.prototype,
      "value",
    )?.set;
    setter?.call(input, next);
    input.dispatchEvent(new Event("input", { bubbles: true }));
    input.dispatchEvent(new Event("change", { bubbles: true }));
  }, value);
}
