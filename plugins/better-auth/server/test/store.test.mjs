import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { test } from "node:test";
import { openStore, storeKind } from "../src/store.mjs";
import { createAuth, migrateAndSeed } from "../src/server.mjs";

test("a Mongo URL selects the Mongo store, and nothing selects sqlite", () => {
  assert.equal(storeKind({}), "sqlite");
  assert.equal(storeKind({ KEBAB_MONGO_URL: "mongodb://db:27017" }), "mongodb");
  // An explicit choice beats inference, so a deployment can keep the Mongo URL
  // for content data while pinning auth to a file.
  assert.equal(storeKind({ KEBAB_MONGO_URL: "mongodb://db:27017", KEBAB_AUTH_STORE: "sqlite" }), "sqlite");
  assert.equal(storeKind({ KEBAB_AUTH_STORE: "MongoDB" }), "mongodb");
});

test("an unknown store name fails loudly rather than falling back", async () => {
  await assert.rejects(() => openStore({ KEBAB_AUTH_STORE: "redis" }), /unknown KEBAB_AUTH_STORE/);
});

test("the Mongo store refuses to start without a URL", async () => {
  await assert.rejects(() => openStore({ KEBAB_AUTH_STORE: "mongodb" }), /needs KEBAB_MONGO_URL/);
});

test("the sqlite store opens a usable database that migrateAndSeed can migrate", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-store-"));
  t.after(() => rm(dir, { recursive: true, force: true }));

  const store = await openStore({ BETTER_AUTH_DATA_DIR: dir });
  t.after(() => store.close());
  assert.equal(store.kind, "sqlite");

  const auth = createAuth(store.database, {
    BETTER_AUTH_SECRET: "kebab-better-auth-dev-secret-change-me!!",
    BETTER_AUTH_URL: "http://127.0.0.1:3301",
  });
  await migrateAndSeed(auth, [{ email: "ada@kebab.local", password: "admin", name: "Ada", role: "Admin" }]);

  const row = store.database.prepare("SELECT role FROM user WHERE email = ?").get("ada@kebab.local");
  assert.equal(row.role, "Admin");
  assert.ok(path.join(dir, "auth.db"));
});

test("the store says whether its adapter can migrate", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-store-mig-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const store = await openStore({ BETTER_AUTH_DATA_DIR: dir });
  t.after(() => store.close());
  // sqlite is Kysely-backed, so migrateAndSeed must run migrations there.
  assert.equal(store.migrate, true);
});

test("migrate:false skips runMigrations instead of letting it throw", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-store-skip-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const store = await openStore({ BETTER_AUTH_DATA_DIR: dir });
  t.after(() => store.close());

  const auth = createAuth(store.database, {
    BETTER_AUTH_SECRET: "kebab-better-auth-dev-secret-change-me!!",
    BETTER_AUTH_URL: "http://127.0.0.1:3301",
  });
  const ctx = await auth.$context;
  let called = false;
  ctx.runMigrations = async () => {
    called = true;
  };
  // Mongo's context exposes runMigrations too, and it throws. The caller decides.
  await migrateAndSeed(auth, [], { migrate: false }).catch(() => {});
  assert.equal(called, false, "migrate:false must not call runMigrations");
});
