import assert from "node:assert/strict";
import { test } from "node:test";
import {
  ACCESS_KEY,
  fail,
  findArticle,
  findCategory,
  json,
  normalizeTheme,
  parseStep,
  readAccess,
  summarize,
  text,
  writeAccess,
} from "./agent-tools.ts";

test("parseStep reads generated step headings only", () => {
  assert.deepEqual(parseStep("Step 3: Open the review panel"), {
    number: 3,
    label: "Open the review panel",
  });
  assert.deepEqual(parseStep("  step 12. Save"), { number: 12, label: "Save" });
  assert.equal(parseStep("Overview"), null);
  assert.equal(parseStep("Steps"), null);
});

const articles = [
  {
    slug: "renew-a-provider-license",
    title: "Renew a provider license",
    category: "Credentialing",
  },
  {
    slug: "reset-a-password",
    title: "Reset a provider portal password",
    category: "Access",
  },
  {
    slug: "add-a-facility",
    title: "Add a new facility to the org tree",
    category: "Facilities",
  },
];

test("findArticle prefers slug, then exact title, then a unique partial", () => {
  assert.equal(
    findArticle(articles, "reset-a-password")?.slug,
    "reset-a-password",
  );
  assert.equal(
    findArticle(articles, "Renew a provider license")?.slug,
    "renew-a-provider-license",
  );
  assert.equal(findArticle(articles, "facility")?.slug, "add-a-facility");
  assert.equal(findArticle(articles, "provider"), null, "ambiguous");
  assert.equal(findArticle(articles, ""), null);
});

test("findCategory is case-insensitive and accepts a unique prefix", () => {
  const categories = ["Access", "Credentialing", "Facilities"];
  assert.equal(findCategory(categories, "credentialing"), "Credentialing");
  assert.equal(findCategory(categories, "fac"), "Facilities");
  assert.equal(findCategory(categories, "x"), null);
});

test("normalizeTheme maps aliases and rejects the rest", () => {
  assert.equal(normalizeTheme("Dark"), "dark");
  assert.equal(normalizeTheme("auto"), "system");
  assert.equal(normalizeTheme("sepia"), null);
});

test("results are MCP text blocks; summarize takes the first line", () => {
  assert.deepEqual(text("hi"), { content: [{ type: "text", text: "hi" }] });
  assert.equal(fail("no").isError, true);
  const result = json({ a: 1 });
  assert.equal(summarize(result), "{");
  assert.equal(summarize(text("one\ntwo")), "one");
  assert.equal(summarize(text("x".repeat(100))).length, 88);
});

test("access defaults off and persists as on/off", () => {
  const store = new Map<string, string>();
  const storage = {
    getItem: (key: string) => store.get(key) ?? null,
    setItem: (key: string, value: string) => void store.set(key, value),
  };
  assert.equal(readAccess(storage), false);
  writeAccess(storage, true);
  assert.equal(store.get(ACCESS_KEY), "on");
  assert.equal(readAccess(storage), true);
  writeAccess(storage, false);
  assert.equal(readAccess(storage), false);
  assert.equal(readAccess(null), false);
});
