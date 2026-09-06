import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  bestPassages,
  buildContext,
  catalogContext,
  citedArticles,
  queryTerms,
  rankArticles,
  rankWithBodies,
  stripMarkdown,
} from "./retrieval.ts";

interface Summary {
  slug: string;
  title: string;
  category: string;
  stale: boolean;
  tags?: string[];
}

function article(
  slug: string,
  title: string,
  category = "Getting Started",
  tags: string[] = [],
): Summary {
  return { slug, title, category, stale: false, tags };
}

const LIBRARY = [
  article("reset-your-password", "Reset your password", "Account", ["login"]),
  article("invite-a-teammate", "Invite a teammate", "Account", ["members"]),
  article("export-a-report", "Export a report", "Reporting", ["csv", "export"]),
];

describe("queryTerms", () => {
  it("drops question filler and collapses plurals", () => {
    assert.deepEqual(queryTerms("How do I export my reports?"), [
      "export",
      "report",
    ]);
  });

  it("is empty when the question is nothing but filler", () => {
    assert.deepEqual(queryTerms("how do I?"), []);
  });
});

describe("rankArticles", () => {
  it("puts the article whose title answers the question first", () => {
    const ranked = rankArticles(LIBRARY, "how do I reset my password", 3);
    assert.equal(ranked[0]?.slug, "reset-your-password");
  });

  it("matches on tags as well as titles", () => {
    const ranked = rankArticles(LIBRARY, "csv", 3);
    assert.deepEqual(
      ranked.map((row) => row.slug),
      ["export-a-report"],
    );
  });

  it("returns nothing when no article mentions the question", () => {
    assert.deepEqual(rankArticles(LIBRARY, "kubernetes ingress", 3), []);
  });

  it("returns nothing for a question with no content words", () => {
    assert.deepEqual(rankArticles(LIBRARY, "how do I?", 3), []);
  });

  it("honours the limit", () => {
    assert.equal(rankArticles(LIBRARY, "account export password", 2).length, 2);
  });
});

describe("rankWithBodies", () => {
  it("promotes the article whose body covers the question", () => {
    const candidates = [
      {
        article: LIBRARY[1]!,
        body: "Invite a teammate from the members page.",
      },
      {
        article: LIBRARY[2]!,
        body: "Choose CSV, then pick a date range for the export.",
      },
    ];
    const ranked = rankWithBodies(candidates, "csv date range", 2);
    assert.equal(ranked[0]?.article.slug, "export-a-report");
  });

  it("keeps candidates whose body never loaded", () => {
    const ranked = rankWithBodies(
      [{ article: LIBRARY[0]!, body: null }],
      "password",
      2,
    );
    assert.equal(ranked.length, 1);
  });
});

describe("stripMarkdown", () => {
  it("removes images, fences, and link targets but keeps link text", () => {
    const body =
      "# Title\n\n![shot](/a.png)\n\nSee [the report](/x) now.\n\n```\ncode\n```";
    const text = stripMarkdown(body);
    assert.ok(!text.includes("/a.png"));
    assert.ok(!text.includes("code"));
    assert.ok(text.includes("See the report now."));
  });
});

describe("bestPassages", () => {
  const body = [
    "This article covers account housekeeping.",
    "",
    "To reset your password, open Settings and choose Reset password.",
    "",
    "Billing lives on a different screen entirely.",
  ].join("\n");

  it("returns the paragraph that mentions the question", () => {
    const passage = bestPassages(body, ["password", "reset"]);
    assert.ok(passage.includes("choose Reset password"));
    assert.ok(!passage.includes("Billing lives"));
  });

  it("falls back to the opening when nothing matches", () => {
    const passage = bestPassages(body, ["kubernetes"]);
    assert.ok(passage.startsWith("This article covers"));
  });

  it("truncates to the character budget", () => {
    const passage = bestPassages(body, ["password"], 30);
    assert.ok(passage.length <= 31, passage);
  });

  it("handles an empty body", () => {
    assert.equal(bestPassages("", ["password"]), "");
  });
});

describe("buildContext", () => {
  it("numbers each source and quotes its title", () => {
    const context = buildContext(
      [{ article: LIBRARY[0]!, body: "Open Settings to reset your password." }],
      "reset password",
    );
    assert.match(context, /^\[1\] "Reset your password" \(Account\)/);
    assert.ok(context.includes("Open Settings"));
  });

  it("still lists an article whose body is missing", () => {
    const context = buildContext(
      [{ article: LIBRARY[1]!, body: null }],
      "invite",
    );
    assert.equal(context, '[1] "Invite a teammate" (Account)');
  });
});

describe("catalogContext", () => {
  it("lists titles with categories, capped at the limit", () => {
    const catalog = catalogContext(LIBRARY, 2);
    assert.equal(catalog.split("\n").length, 2);
    assert.ok(catalog.startsWith('- "Reset your password" (Account)'));
  });
});

describe("citedArticles", () => {
  it("keeps only the sources the answer named", () => {
    const cited = citedArticles(
      'Open "Reset your password" and follow the steps.',
      LIBRARY,
    );
    assert.deepEqual(
      cited.map((row) => row.slug),
      ["reset-your-password"],
    );
  });

  it("is empty when the answer named nothing", () => {
    assert.deepEqual(citedArticles("I do not know.", LIBRARY), []);
  });
});
