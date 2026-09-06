import { createRequire } from "node:module";
import type { Page } from "@playwright/test";
import { expect, test } from "@playwright/test";
import { accounts, type DocsAccount } from "../support/env.ts";
import { signIn } from "../support/login.ts";

/**
 * WCAG 2.1 AA regression gate.
 *
 * The ADA is enforced against WCAG 2.1 AA, so every surface is scanned with
 * axe-core under both themes and at a 320px viewport, where reflow tends to
 * push text onto tinted chips and break contrast. Automated rules catch only
 * part of the standard; the keyboard, focus-order, and captioning behaviour
 * they cannot see is asserted in a11y-keyboard.spec.ts.
 *
 * A failure prints the rule, its impact, and the offending markup.
 */
const require = createRequire(import.meta.url);
const axeSource: string = require("axe-core").source;

const WCAG_TAGS = [
  "wcag2a",
  "wcag2aa",
  "wcag21a",
  "wcag21aa",
  "best-practice",
];

interface Violation {
  id: string;
  impact: string | null;
  help: string;
  nodes: { target: string[]; html: string; failureSummary?: string }[];
}

async function scan(page: Page): Promise<Violation[]> {
  await page.evaluate(axeSource);
  return page.evaluate(async (tags) => {
    const results = await (
      window as unknown as {
        axe: {
          run: (
            context: Document,
            options: unknown,
          ) => Promise<{ violations: Violation[] }>;
        };
      }
    ).axe.run(document, {
      runOnly: { type: "tag", values: tags },
      resultTypes: ["violations"],
    });
    return results.violations;
  }, WCAG_TAGS);
}

function report(where: string, violations: Violation[]): string {
  return violations
    .map((violation) => {
      const nodes = violation.nodes
        .slice(0, 3)
        .map(
          (node) =>
            `      ${node.target.join(" ")}\n        ${node.html.slice(0, 160)}`,
        )
        .join("\n");
      return `  [${violation.impact}] ${violation.id} — ${violation.help} (${violation.nodes.length} node(s)) on ${where}\n${nodes}`;
    })
    .join("\n");
}

async function expectClean(page: Page, where: string): Promise<void> {
  const violations = await scan(page);
  expect(violations.length, `\n${report(where, violations)}\n`).toBe(0);
}

const PUBLISHED_SLUG = "review-and-approve-a-pending-document-request";

async function open(
  page: Page,
  account: DocsAccount | null,
  path: string,
): Promise<void> {
  if (account) {
    await signIn(page, account);
    await page.goto(path);
  } else {
    await page.goto(path);
  }
  await page.waitForLoadState("networkidle");
}

test("login page", async ({ page }) => {
  await open(page, null, "/login");
  await expect(page.getByRole("heading", { name: "Sign in" })).toBeVisible();
  await expectClean(page, "/login");
});

test("knowledge base listing", async ({ page }) => {
  await open(page, accounts.reader, "/");
  await expectClean(page, "/");
});

test("article with a walkthrough", async ({ page }) => {
  await open(page, accounts.reader, `/articles/${PUBLISHED_SLUG}`);
  // The page title and the article body both carry an <h1>; the body's is
  // the ingested markdown repeating its own title.
  await expect(page.getByRole("heading", { level: 1 }).first()).toBeVisible();
  await expectClean(page, `/articles/${PUBLISHED_SLUG}`);
});

test("search modal with results", async ({ page }) => {
  await open(page, accounts.reader, "/");
  await page.keyboard.press("Meta+k");
  const dialog = page.getByRole("dialog", {
    name: "Search the knowledge base",
  });
  await expect(dialog).toBeVisible();
  await page.keyboard.type("a");
  await expectClean(page, "search modal");
});

test("account menu and notifications", async ({ page }) => {
  await open(page, accounts.reader, "/");
  await page.getByRole("button", { name: "Account", exact: true }).click();
  await expectClean(page, "account menu");
  await page.keyboard.press("Escape");
  await page.getByRole("button", { name: /notification/i }).first().click();
  await expectClean(page, "notifications");
});

test("review queue and one review", async ({ page }) => {
  await open(page, accounts.reviewer, "/reviews");
  await expectClean(page, "/reviews");
  const first = page.locator("a[href^='/reviews/']").first();
  if (await first.count()) {
    await first.click();
    await page.waitForLoadState("networkidle");
    await expectClean(page, "/reviews/:id");
  }
});

test("settings", async ({ page }) => {
  await open(page, accounts.reader, "/settings");
  await expectClean(page, "/settings");
});

test("feedback triage", async ({ page }) => {
  await open(page, accounts.admin, "/feedback");
  await expectClean(page, "/feedback");
});
