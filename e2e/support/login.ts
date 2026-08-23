import type { Page } from "@playwright/test";
import { accounts } from "./env.ts";

export async function signIn(
  page: Page,
  account: (typeof accounts)[keyof typeof accounts],
): Promise<void> {
  await page.goto("/login");
  await page.locator('input[name="email"]').fill(account.email);
  await page.locator('input[name="password"]').fill(account.password);
  await page.getByRole("button", { name: "Sign in", exact: true }).click();
  await page.waitForURL((url) => !url.pathname.endsWith("/login"));
}
