import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { MongoMemoryServer } from "mongodb-memory-server";
import { MongoClient, type Db } from "mongodb";
import { ensureIndexes, handle } from "../src/plugin.ts";
import { subjects } from "../src/subjects.ts";

let server: MongoMemoryServer;
let client: MongoClient;
let db: Db;

const ask = async (subject: string, payload: unknown) => {
  const raw = await handle(
    db,
    subject,
    Buffer.from(JSON.stringify({ requestId: "r1", payload }), "utf8"),
  );
  return JSON.parse(raw.toString("utf8")) as {
    ok: boolean;
    body: unknown;
    error: { code: string; slug?: string } | null;
  };
};

const article = (id: string, slug: string, title: string, revisions: unknown[] = [], publishedRevisionId: string | null = null) => ({
  id,
  slug,
  category: "incident-reporting",
  title,
  publishedRevisionId,
  revisions,
  audit: [],
});

before(async () => {
  server = await MongoMemoryServer.create();
  client = new MongoClient(server.getUri());
  await client.connect();
  db = client.db("kebab-plugin");
  await ensureIndexes(db);
});

after(async () => {
  await client.close();
  await server.stop();
});

test("create, unique slug on create and save, miss, published listing", async () => {
  const first = article("a1", "alpha-slug", "Alpha");
  const second = article("a2", "beta-slug", "Beta");
  assert.equal((await ask(subjects.articlesCreate, first)).ok, true);
  assert.equal((await ask(subjects.articlesCreate, second)).ok, true);

  const conflict = await ask(subjects.articlesCreate, article("a3", "alpha-slug", "Other"));
  assert.equal(conflict.ok, false);
  assert.equal(conflict.error?.code, "slug_conflict");
  assert.equal(conflict.error?.slug, "alpha-slug");

  const found = await ask(subjects.articlesFindBySlug, { slug: "beta-slug" });
  assert.equal((found.body as { id: string }).id, "a2");
  const byId = await ask(subjects.articlesFindById, { id: "a2" });
  assert.equal((byId.body as { id: string }).id, "a2");

  const missing = await ask(subjects.articlesFindById, { id: "missing-id" });
  assert.equal(missing.ok, true);
  assert.equal(missing.body, null);

  const late = await ask(subjects.articlesSave, article("a4", "gamma-slug", "Gamma"));
  assert.equal(late.ok, true);

  const saveConflict = await ask(subjects.articlesSave, article("a5", "alpha-slug", "Impostor"));
  assert.equal(saveConflict.ok, false);
  assert.equal(saveConflict.error?.code, "slug_conflict");

  const withRevision = article(
    "a1",
    "alpha-slug",
    "Alpha",
    [
      {
        id: "rev-1",
        status: "inReview",
        body: "# Alpha",
        sourceRunId: "run-1",
        featureFlag: null,
        tags: ["tag"],
        relatedSlugs: [],
        assetKeys: ["alpha-slug/rev-1/a.png"],
        notifications: [],
        standards: [],
        version: null,
        createdAt: "2026-01-01T00:00:00.000Z",
        createdBy: "docs-pipeline",
      },
    ],
  );
  assert.equal((await ask(subjects.articlesSave, withRevision)).ok, true);

  const inReview = await ask(subjects.articlesFindByRevisionStatus, { status: "inReview" });
  const slugs = (inReview.body as Array<{ slug: string }>).map((row) => row.slug);
  assert.deepEqual(slugs, ["alpha-slug"]);

  const published = await ask(subjects.articlesFindPublished, {});
  assert.deepEqual(published.body, []);
});

test("bookmarks list newest live rows", async () => {
  await ask(subjects.bookmarksSave, {
    id: "u1:old",
    uid: "u1",
    slug: "old",
    createdAt: "2026-01-01T00:00:00.000Z",
    redactedAt: null,
  });
  await ask(subjects.bookmarksSave, {
    id: "u1:new",
    uid: "u1",
    slug: "new",
    createdAt: "2026-01-02T00:00:00.000Z",
    redactedAt: null,
  });
  await ask(subjects.bookmarksSave, {
    id: "u1:gone",
    uid: "u1",
    slug: "gone",
    createdAt: "2026-01-03T00:00:00.000Z",
    redactedAt: "2026-01-04T00:00:00.000Z",
  });
  const listed = await ask(subjects.bookmarksListSaved, { uid: "u1" });
  assert.deepEqual(
    (listed.body as Array<{ slug: string }>).map((row) => row.slug),
    ["new", "old"],
  );
});

test("profiles hide redacted rows", async () => {
  await ask(subjects.profilesSave, {
    uid: "u1",
    displayName: "Rhea",
    title: null,
    credentials: "RN",
    bio: null,
    photoKey: null,
    displayConsent: true,
    redactedAt: null,
  });
  const live = await ask(subjects.profilesFindByUid, { uid: "u1" });
  assert.equal((live.body as { credentials: string }).credentials, "RN");
  await ask(subjects.profilesSave, {
    uid: "u1",
    displayName: "",
    title: null,
    credentials: null,
    bio: null,
    photoKey: null,
    displayConsent: false,
    redactedAt: "2026-01-02T00:00:00.000Z",
  });
  const hidden = await ask(subjects.profilesFindByUid, { uid: "u1" });
  assert.equal(hidden.body, null);
});

test("appearance load and save round-trip as a json envelope", async () => {
  const missing = await ask(subjects.appearanceLoad, {});
  assert.equal(missing.ok, true);
  assert.equal((missing.body as { json: string }).json, "{}");

  const saved = await ask(subjects.appearanceSave, { json: '{"companyName":"Acme"}' });
  assert.equal(saved.ok, true);
  const loaded = await ask(subjects.appearanceLoad, {});
  assert.equal((loaded.body as { json: string }).json, '{"companyName":"Acme"}');
});

/**
 * Every list query the plugin makes, with the filter and sort it uses. A plan
 * that collection-scans, or that sorts in memory after the scan, is the one
 * that works on a laptop and fails on a tenant with real data — Mongo aborts
 * an in-memory sort past 32 MB rather than degrading.
 */
const listQueries: Array<{
  name: string;
  collection: string;
  filter: object;
  sort: Record<string, 1 | -1>;
}> = [
  {
    name: "published articles",
    collection: "articles",
    filter: { publishedRevisionId: { $type: "string" } },
    sort: { slug: 1 },
  },
  {
    name: "articles by revision status",
    collection: "articles",
    filter: { "revisions.status": "inReview" },
    sort: { slug: 1 },
  },
  {
    name: "reviews for an article",
    collection: "reviews",
    filter: { articleId: "a1" },
    sort: { createdAt: -1 },
  },
  {
    name: "saved bookmarks",
    collection: "bookmarks",
    filter: { uid: "u1", redactedAt: null },
    sort: { createdAt: -1 },
  },
  {
    name: "followed categories",
    collection: "subscriptions",
    filter: { uid: "u1", redactedAt: null },
    sort: { createdAt: -1 },
  },
  {
    name: "followers of a category",
    collection: "subscriptions",
    filter: { category: "incident-reporting", redactedAt: null },
    sort: { createdAt: -1 },
  },
  {
    name: "inbox",
    collection: "inbox",
    filter: { recipientUid: "u1", redactedAt: null },
    sort: { createdAt: -1 },
  },
  { name: "feedback triage", collection: "feedback", filter: {}, sort: { createdAt: -1 } },
  {
    name: "article request triage",
    collection: "articleRequests",
    filter: {},
    sort: { createdAt: -1 },
  },
  {
    name: "article requests for an article",
    collection: "articleRequests",
    filter: { articleId: "a1" },
    sort: { createdAt: -1 },
  },
  {
    name: "helpfulness for a slug",
    collection: "helpfulness",
    filter: { slug: "alpha-slug" },
    sort: { createdAt: -1 },
  },
  {
    name: "prints for an article",
    collection: "printAudits",
    filter: { articleId: "a1" },
    sort: { printedAt: -1 },
  },
];

const stages = (plan: Record<string, unknown>): string[] => {
  const seen = [String(plan.stage ?? "")];
  const child = plan.inputStage as Record<string, unknown> | undefined;
  return child ? [...seen, ...stages(child)] : seen;
};

for (const query of listQueries) {
  test(`${query.name} is served from an index`, async () => {
    const explained = (await db
      .collection(query.collection)
      .find(query.filter)
      .sort(query.sort)
      .explain("queryPlanner")) as {
      queryPlanner: { winningPlan: Record<string, unknown> };
    };

    const plan = stages(explained.queryPlanner.winningPlan);
    assert.ok(!plan.includes("COLLSCAN"), `${query.name} scans the collection: ${plan.join(" > ")}`);
    assert.ok(!plan.includes("SORT"), `${query.name} sorts in memory: ${plan.join(" > ")}`);
  });
}

test("an article patch appends and moves in one atomic update", async () => {
  const body = "x".repeat(2048);
  await ask(
    subjects.articlesCreate,
    article("p1", "patch-slug", "Patch", [
      { id: "rev-1", status: "inReview", body, createdAt: "2026-01-01T00:00:00.000Z" },
    ]),
  );

  // Ingest's shape: supersede the old head and append a new revision at once.
  // Two operators over `revisions` would be a conflict, so this is the case
  // that proves the pipeline form.
  const patched = await ask(subjects.articlesPatch, {
    id: "p1",
    publishedRevisionId: null,
    addedRevisions: [
      { id: "rev-2", status: "inReview", body, createdAt: "2026-01-02T00:00:00.000Z" },
    ],
    movedRevisions: [{ revisionId: "rev-1", status: "superseded", version: null }],
    addedAudit: [{ revisionId: "rev-2", toStatus: "inReview" }],
  });
  assert.equal(patched.ok, true);

  const stored = (await ask(subjects.articlesFindById, { id: "p1" })).body as {
    revisions: Array<{ id: string; status: string; body: string; version?: string }>;
    audit: unknown[];
    publishedRevisionId: string | null;
  };
  assert.deepEqual(
    stored.revisions.map((revision) => [revision.id, revision.status]),
    [["rev-1", "superseded"], ["rev-2", "inReview"]],
  );
  // The bodies were never sent, so they must have survived untouched.
  assert.equal(stored.revisions[0].body, body);
  assert.equal(stored.audit.length, 1);

  // Publishing stamps a version on the revision that moved and nothing else.
  await ask(subjects.articlesPatch, {
    id: "p1",
    publishedRevisionId: "rev-2",
    addedRevisions: [],
    movedRevisions: [{ revisionId: "rev-2", status: "published", version: "1.0" }],
    addedAudit: [{ revisionId: "rev-2", toStatus: "published" }],
  });
  const live = (await ask(subjects.articlesFindById, { id: "p1" })).body as {
    revisions: Array<{ id: string; status: string; version?: string }>;
    audit: unknown[];
    publishedRevisionId: string | null;
  };
  assert.equal(live.publishedRevisionId, "rev-2");
  assert.equal(live.revisions[1].status, "published");
  assert.equal(live.revisions[1].version, "1.0");
  assert.equal(live.revisions[0].version, undefined);
  assert.equal(live.audit.length, 2);
});

test("patching a record that is not there is an error, not a silent insert", async () => {
  const missing = await ask(subjects.articlesPatch, {
    id: "no-such-article",
    publishedRevisionId: null,
    addedRevisions: [],
    movedRevisions: [],
    addedAudit: [],
  });
  assert.equal(missing.ok, false);
  assert.equal(await db.collection("articles").countDocuments({ _id: "no-such-article" }), 0);

  const noReview = await ask(subjects.reviewsPatch, {
    id: "no-such-review",
    articleId: "p1",
    headRevisionId: "rev-2",
    assignees: null,
    addedCommitRevisionIds: [],
    addedVerdicts: [],
  });
  assert.equal(noReview.ok, false);
});

test("a review patch appends verdicts and replaces assignees", async () => {
  await ask(subjects.reviewsSave, {
    id: "r-patch",
    articleId: "p1",
    slug: "patch-slug",
    baseRevisionId: null,
    headRevisionId: "rev-1",
    commitRevisionIds: ["rev-1"],
    assignees: ["u1"],
    verdicts: [{ kind: "comment", revisionId: "rev-1" }],
    createdAt: "2026-01-01T00:00:00.000Z",
    createdBy: "docs-pipeline",
  });

  assert.equal(
    (await ask(subjects.reviewsPatch, {
      id: "r-patch",
      articleId: "p1",
      headRevisionId: "rev-2",
      assignees: ["u2", "u3"],
      addedCommitRevisionIds: ["rev-2"],
      addedVerdicts: [{ kind: "approve", revisionId: "rev-2" }],
    })).ok,
    true,
  );

  const stored = (await ask(subjects.reviewsFindByArticleId, { articleId: "p1" })).body as {
    headRevisionId: string;
    assignees: string[];
    commitRevisionIds: string[];
    verdicts: Array<{ kind: string }>;
  };
  assert.equal(stored.headRevisionId, "rev-2");
  // Assignees are set, so the old list is gone; the append-only lists kept theirs.
  assert.deepEqual(stored.assignees, ["u2", "u3"]);
  assert.deepEqual(stored.commitRevisionIds, ["rev-1", "rev-2"]);
  assert.deepEqual(stored.verdicts.map((verdict) => verdict.kind), ["comment", "approve"]);

  // A patch that touches neither list leaves both alone.
  await ask(subjects.reviewsPatch, {
    id: "r-patch",
    articleId: "p1",
    headRevisionId: "rev-2",
    assignees: null,
    addedCommitRevisionIds: [],
    addedVerdicts: [],
  });
  const after = (await ask(subjects.reviewsFindByArticleId, { articleId: "p1" })).body as {
    assignees: string[];
    verdicts: unknown[];
  };
  assert.deepEqual(after.assignees, ["u2", "u3"]);
  assert.equal(after.verdicts.length, 2);
});

test("mark all read is one write and touches only this reader's unread rows", async () => {
  const rows = [
    { id: "n1", recipientUid: "u1", readAt: null, redactedAt: null, createdAt: "2026-01-01T00:00:00.000Z" },
    { id: "n2", recipientUid: "u1", readAt: null, redactedAt: null, createdAt: "2026-01-02T00:00:00.000Z" },
    { id: "n3", recipientUid: "u1", readAt: "2026-01-01T00:00:00.000Z", redactedAt: null, createdAt: "2026-01-03T00:00:00.000Z" },
    { id: "n4", recipientUid: "u2", readAt: null, redactedAt: null, createdAt: "2026-01-04T00:00:00.000Z" },
  ];
  for (const row of rows) {
    await ask(subjects.inboxSave, row);
  }

  const marked = await ask(subjects.inboxMarkAllRead, { uid: "u1", at: "2026-02-01T00:00:00.000Z" });
  assert.equal(marked.body, 2);

  const mine = (await ask(subjects.inboxListInbox, { uid: "u1" })).body as Array<{
    id: string;
    readAt: string;
  }>;
  assert.equal(mine.every((row) => row.readAt !== null), true);
  // An already-read row keeps the time it was first read.
  assert.equal(mine.find((row) => row.id === "n3")?.readAt, "2026-01-01T00:00:00.000Z");
  // The other reader is untouched.
  const theirs = (await ask(subjects.inboxListInbox, { uid: "u2" })).body as Array<{ readAt: string | null }>;
  assert.equal(theirs[0].readAt, null);

  // Nothing left unread, so a second sweep moves nothing.
  assert.equal((await ask(subjects.inboxMarkAllRead, { uid: "u1", at: "2026-02-02T00:00:00.000Z" })).body, 0);
});
