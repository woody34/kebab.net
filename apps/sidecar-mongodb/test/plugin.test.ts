import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { MongoMemoryServer } from "mongodb-memory-server";
import { MongoClient, type Db } from "mongodb";
import { ensureIndexes, handle } from "../src/plugin.ts";
import { subjects as subjects_ } from "../src/subjects.ts";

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
  assert.equal((await ask(subjects_.articlesCreate, first)).ok, true);
  assert.equal((await ask(subjects_.articlesCreate, second)).ok, true);

  const conflict = await ask(subjects_.articlesCreate, article("a3", "alpha-slug", "Other"));
  assert.equal(conflict.ok, false);
  assert.equal(conflict.error?.code, "slug_conflict");
  assert.equal(conflict.error?.slug, "alpha-slug");

  const found = await ask(subjects_.articlesFindBySlug, { slug: "beta-slug" });
  assert.equal((found.body as { id: string }).id, "a2");
  const byId = await ask(subjects_.articlesFindById, { id: "a2" });
  assert.equal((byId.body as { id: string }).id, "a2");

  const missing = await ask(subjects_.articlesFindById, { id: "missing-id" });
  assert.equal(missing.ok, true);
  assert.equal(missing.body, null);

  const late = await ask(subjects_.articlesSave, article("a4", "gamma-slug", "Gamma"));
  assert.equal(late.ok, true);

  const saveConflict = await ask(subjects_.articlesSave, article("a5", "alpha-slug", "Impostor"));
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
  assert.equal((await ask(subjects_.articlesSave, withRevision)).ok, true);

  const inReview = await ask(subjects_.articlesFindByRevisionStatus, { status: "inReview" });
  const slugs = (inReview.body as Array<{ slug: string }>).map((row) => row.slug);
  assert.deepEqual(slugs, ["alpha-slug"]);

  const published = await ask(subjects_.articlesFindPublished, {});
  assert.deepEqual(published.body, []);
});

test("bookmarks list newest live rows", async () => {
  await ask(subjects_.bookmarksSave, {
    id: "u1:old",
    uid: "u1",
    slug: "old",
    createdAt: "2026-01-01T00:00:00.000Z",
    redactedAt: null,
  });
  await ask(subjects_.bookmarksSave, {
    id: "u1:new",
    uid: "u1",
    slug: "new",
    createdAt: "2026-01-02T00:00:00.000Z",
    redactedAt: null,
  });
  await ask(subjects_.bookmarksSave, {
    id: "u1:gone",
    uid: "u1",
    slug: "gone",
    createdAt: "2026-01-03T00:00:00.000Z",
    redactedAt: "2026-01-04T00:00:00.000Z",
  });
  const listed = await ask(subjects_.bookmarksListSaved, { uid: "u1" });
  assert.deepEqual(
    (listed.body as Array<{ slug: string }>).map((row) => row.slug),
    ["new", "old"],
  );
});

test("profiles hide redacted rows", async () => {
  await ask(subjects_.profilesSave, {
    uid: "u1",
    displayName: "Rhea",
    title: null,
    credentials: "RN",
    bio: null,
    photoKey: null,
    displayConsent: true,
    redactedAt: null,
  });
  const live = await ask(subjects_.profilesFindByUid, { uid: "u1" });
  assert.equal((live.body as { credentials: string }).credentials, "RN");
  await ask(subjects_.profilesSave, {
    uid: "u1",
    displayName: "",
    title: null,
    credentials: null,
    bio: null,
    photoKey: null,
    displayConsent: false,
    redactedAt: "2026-01-02T00:00:00.000Z",
  });
  const hidden = await ask(subjects_.profilesFindByUid, { uid: "u1" });
  assert.equal(hidden.body, null);
});

test("appearance load and save round-trip as a json envelope", async () => {
  const missing = await ask(subjects_.appearanceLoad, {});
  assert.equal(missing.ok, true);
  assert.equal((missing.body as { json: string }).json, "{}");

  const saved = await ask(subjects_.appearanceSave, { json: '{"companyName":"Acme"}' });
  assert.equal(saved.ok, true);
  const loaded = await ask(subjects_.appearanceLoad, {});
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
    subjects_.articlesCreate,
    article("p1", "patch-slug", "Patch", [
      { id: "rev-1", status: "inReview", body, createdAt: "2026-01-01T00:00:00.000Z" },
    ]),
  );

  // Ingest's shape: supersede the old head and append a new revision at once.
  // Two operators over `revisions` would be a conflict, so this is the case
  // that proves the pipeline form.
  const patched = await ask(subjects_.articlesPatch, {
    id: "p1",
    publishedRevisionId: null,
    addedRevisions: [
      { id: "rev-2", status: "inReview", body, createdAt: "2026-01-02T00:00:00.000Z" },
    ],
    movedRevisions: [{ revisionId: "rev-1", status: "superseded", version: null }],
    addedAudit: [{ revisionId: "rev-2", toStatus: "inReview" }],
  });
  assert.equal(patched.ok, true);

  const stored = (await ask(subjects_.articlesFindById, { id: "p1" })).body as {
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
  await ask(subjects_.articlesPatch, {
    id: "p1",
    publishedRevisionId: "rev-2",
    addedRevisions: [],
    movedRevisions: [{ revisionId: "rev-2", status: "published", version: "1.0" }],
    addedAudit: [{ revisionId: "rev-2", toStatus: "published" }],
  });
  const live = (await ask(subjects_.articlesFindById, { id: "p1" })).body as {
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
  const missing = await ask(subjects_.articlesPatch, {
    id: "no-such-article",
    publishedRevisionId: null,
    addedRevisions: [],
    movedRevisions: [],
    addedAudit: [],
  });
  assert.equal(missing.ok, false);
  assert.equal(await db.collection("articles").countDocuments({ _id: "no-such-article" }), 0);

  const noReview = await ask(subjects_.reviewsPatch, {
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
  await ask(subjects_.reviewsSave, {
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
    (await ask(subjects_.reviewsPatch, {
      id: "r-patch",
      articleId: "p1",
      headRevisionId: "rev-2",
      assignees: ["u2", "u3"],
      addedCommitRevisionIds: ["rev-2"],
      addedVerdicts: [{ kind: "approve", revisionId: "rev-2" }],
    })).ok,
    true,
  );

  const stored = (await ask(subjects_.reviewsFindByArticleId, { articleId: "p1" })).body as {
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
  await ask(subjects_.reviewsPatch, {
    id: "r-patch",
    articleId: "p1",
    headRevisionId: "rev-2",
    assignees: null,
    addedCommitRevisionIds: [],
    addedVerdicts: [],
  });
  const after = (await ask(subjects_.reviewsFindByArticleId, { articleId: "p1" })).body as {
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
    await ask(subjects_.inboxSave, row);
  }

  const marked = await ask(subjects_.inboxMarkAllRead, { uid: "u1", at: "2026-02-01T00:00:00.000Z" });
  assert.equal(marked.body, 2);

  const mine = (await ask(subjects_.inboxListInbox, { uid: "u1" })).body as Array<{
    id: string;
    readAt: string;
  }>;
  assert.equal(mine.every((row) => row.readAt !== null), true);
  // An already-read row keeps the time it was first read.
  assert.equal(mine.find((row) => row.id === "n3")?.readAt, "2026-01-01T00:00:00.000Z");
  // The other reader is untouched.
  const theirs = (await ask(subjects_.inboxListInbox, { uid: "u2" })).body as Array<{ readAt: string | null }>;
  assert.equal(theirs[0].readAt, null);

  // Nothing left unread, so a second sweep moves nothing.
  assert.equal((await ask(subjects_.inboxMarkAllRead, { uid: "u1", at: "2026-02-02T00:00:00.000Z" })).body, 0);
});

test("sign-in counters refuse past the threshold and expire on their own", async () => {
  const policy = { maxFailures: 3, windowMs: 15 * 60_000, refusalMs: 10 * 60_000 };
  const subjects = ["account:audit@kebab.local", "client:203.0.113.7"];
  // Seconds apart and well inside the window, which is what a run of guesses
  // looks like. Attempts spaced exactly one window apart never accumulate,
  // which is the throttle working rather than failing.
  const at = (seconds: number) => new Date(Date.UTC(2026, 8, 7, 12, 0, seconds)).toISOString();

  const fail = (now: string) => ask(subjects_.loginThrottleFail, { subjects, now, ...policy });
  const peek = (now: string) => ask(subjects_.loginThrottleRefusedUntil, { subjects, now });

  assert.equal((await fail(at(0))).body.refusedUntil, null);
  assert.equal((await fail(at(1))).body.refusedUntil, null);
  const tripped = (await fail(at(2))).body.refusedUntil as string;
  assert.ok(tripped, "third failure should have earned a refusal");

  // Still refused inside the lockout, and it is the refusal that was stored.
  assert.equal((await peek(at(60))).body.refusedUntil, tripped);
  // And no longer, once it has run out.
  assert.equal((await peek(at(11 * 60))).body.refusedUntil, null);

  // Both subjects were counted, not just the first.
  const rows = await db.collection("loginAttempts").find({ _id: { $in: subjects } }).toArray();
  assert.equal(rows.length, 2);
  // The TTL sweeps on the later of the window and the refusal, so a row cannot
  // be swept while it is still the thing enforcing a lockout.
  for (const row of rows) {
    assert.ok(new Date(row.expiresAt) >= new Date(tripped));
  }
});

test("a successful sign-in clears the subjects it was counted against", async () => {
  const subjects = ["account:cleared@kebab.local"];
  const now = new Date(Date.UTC(2026, 8, 7, 13, 0)).toISOString();
  await ask(subjects_.loginThrottleFail, { subjects, now, maxFailures: 2, windowMs: 60_000, refusalMs: 60_000 });
  const cleared = await ask(subjects_.loginThrottleSucceed, { subjects });
  assert.equal(cleared.body, 1);
  assert.equal(await db.collection("loginAttempts").countDocuments({ _id: subjects[0] }), 0);
});

test("a window that ran out starts the count again, but a standing refusal does not", async () => {
  const policy = { maxFailures: 2, windowMs: 60_000, refusalMs: 600_000 };
  const subjects = ["account:window@kebab.local"];
  const at = (seconds: number) => new Date(Date.UTC(2026, 8, 7, 14, 0, seconds)).toISOString();
  const fail = (now: string) => ask(subjects_.loginThrottleFail, { subjects, now, ...policy });

  assert.equal((await fail(at(0))).body.refusedUntil, null);
  // Ninety seconds on, the minute-long window has gone, so this counts as a
  // first failure rather than the second of a pair.
  assert.equal((await fail(at(90))).body.refusedUntil, null);
  const tripped = (await fail(at(100))).body.refusedUntil as string;
  assert.ok(tripped, "two failures inside one window should refuse");

  // The refusal outlives the window that earned it. Expiring the count while
  // the lockout stands would hand the budget straight back.
  assert.equal((await fail(at(200))).body.refusedUntil, tripped);
});

test("a session is live until it is revoked or its time runs out", async () => {
  const open = (sessionId: string, uid: string, expiresAt: string) =>
    ask(subjects_.sessionsOpen, {
      id: sessionId,
      uid,
      roles: ["Admin"],
      issuedAt: "2026-09-07T12:00:00.000Z",
      expiresAt,
    });
  const find = (sessionId: string, now: string) =>
    ask(subjects_.sessionsFind, { id: sessionId, now });

  await open("s1", "u9", "2026-09-08T00:00:00.000Z");
  const live = (await find("s1", "2026-09-07T13:00:00.000Z")).body as { uid: string; roles: string[] };
  assert.equal(live.uid, "u9");
  assert.deepEqual(live.roles, ["Admin"]);

  // Past its time it is gone whatever the TTL has got round to sweeping.
  assert.equal((await find("s1", "2026-09-09T00:00:00.000Z")).body, null);

  // A logout ends it for every instance, not just the browser that asked.
  assert.equal((await ask(subjects_.sessionsRevoke, { id: "s1" })).body, 1);
  assert.equal((await find("s1", "2026-09-07T13:00:00.000Z")).body, null);
});

test("revoking a person ends every session they hold", async () => {
  const expiresAt = "2026-09-08T00:00:00.000Z";
  for (const sessionId of ["r1", "r2", "r3"]) {
    await ask(subjects_.sessionsOpen, {
      id: sessionId,
      uid: sessionId === "r3" ? "someone-else" : "u8",
      roles: ["Reader"],
      issuedAt: "2026-09-07T12:00:00.000Z",
      expiresAt,
    });
  }

  assert.equal((await ask(subjects_.sessionsRevokeAll, { uid: "u8" })).body, 2);
  const now = "2026-09-07T13:00:00.000Z";
  assert.equal((await ask(subjects_.sessionsFind, { id: "r1", now })).body, null);
  assert.equal((await ask(subjects_.sessionsFind, { id: "r2", now })).body, null);
  // Someone else's session is untouched.
  assert.ok((await ask(subjects_.sessionsFind, { id: "r3", now })).body);
});
