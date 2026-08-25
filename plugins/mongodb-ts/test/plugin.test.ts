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
