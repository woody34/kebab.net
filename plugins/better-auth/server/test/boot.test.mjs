import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { test } from "node:test";
import Database from "better-sqlite3";
import { createAuth, migrateAndSeed } from "../src/server.mjs";

const seed = [
  { email: "rhea@kebab.local", password: "reader", name: "Rhea", role: "Reader" },
  { email: "root@kebab.local", password: "root", name: "Root", role: "Root" },
];

test("migrates sqlite before seeding demo users, and reseeding is idempotent", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-ba-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const database = new Database(path.join(dir, "auth.db"));
  t.after(() => database.close());

  const missing = database.prepare("SELECT name FROM sqlite_master WHERE name = 'user'").get();
  assert.equal(missing, undefined);

  const auth = createAuth(database, {
    BETTER_AUTH_SECRET: "kebab-better-auth-dev-secret-change-me!!",
    BETTER_AUTH_URL: "http://127.0.0.1:3301",
  });
  await migrateAndSeed(auth, seed);

  const rhea = database.prepare("SELECT email, role, name FROM user WHERE email = ?").get("rhea@kebab.local");
  assert.equal(rhea.role, "Reader");
  assert.equal(rhea.name, "Rhea");
  const root = database.prepare("SELECT role FROM user WHERE email = ?").get("root@kebab.local");
  assert.equal(root.role, "Root");

  await migrateAndSeed(auth, [
    { email: "rhea@kebab.local", password: "reader", name: "Rhea Reader", role: "Reader" },
  ]);
  const updated = database.prepare("SELECT name FROM user WHERE email = ?").get("rhea@kebab.local");
  assert.equal(updated.name, "Rhea Reader");
});

test("auth bus sign-in and verify return a kebab session", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-ba-bus-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const database = new Database(path.join(dir, "auth.db"));
  t.after(() => database.close());

  const auth = createAuth(database, {
    BETTER_AUTH_SECRET: "kebab-better-auth-dev-secret-change-me!!",
    BETTER_AUTH_URL: "http://127.0.0.1:3301",
  });
  await migrateAndSeed(auth, seed);
  const { handleAuth } = await import("../src/bus.mjs");

  const signedIn = await handleAuth(
    auth,
    "kebab.auth.signIn",
    Buffer.from(JSON.stringify({ requestId: "r1", payload: { email: "rhea@kebab.local", password: "reader" } })),
  );
  assert.equal(signedIn.ok, true);
  assert.equal(signedIn.body.email, "rhea@kebab.local");
  assert.deepEqual(signedIn.body.roles, ["Reader"]);

  const refused = await handleAuth(
    auth,
    "kebab.auth.signIn",
    Buffer.from(JSON.stringify({ requestId: "r2", payload: { email: "rhea@kebab.local", password: "nope" } })),
  );
  assert.equal(refused.ok, false);
  assert.equal(refused.error.code, "invalid_token");

  const session = await auth.api.signInEmail({
    body: { email: "rhea@kebab.local", password: "reader" },
  });
  const token = session?.token;
  assert.equal(typeof token, "string");
  const verified = await handleAuth(
    auth,
    "kebab.auth.verify",
    Buffer.from(JSON.stringify({ requestId: "r3", payload: { token } })),
  );
  assert.equal(verified.ok, true);
  assert.equal(verified.body.email, "rhea@kebab.local");
  assert.deepEqual(verified.body.roles, ["Reader"]);

  const missing = await handleAuth(
    auth,
    "kebab.auth.verify",
    Buffer.from(JSON.stringify({ requestId: "r4", payload: {} })),
  );
  assert.equal(missing.ok, false);
  assert.equal(missing.error.code, "missing_token");
});

test("sign-in returns the seeded Admin role so Ada can open Review and Feedback", async (t) => {
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-ba-admin-"));
  t.after(() => rm(dir, { recursive: true, force: true }));
  const database = new Database(path.join(dir, "auth.db"));
  t.after(() => database.close());

  const auth = createAuth(database, {
    BETTER_AUTH_SECRET: "kebab-better-auth-dev-secret-change-me!!",
    BETTER_AUTH_URL: "http://127.0.0.1:3301",
  });
  await migrateAndSeed(auth, [
    { email: "ada@kebab.local", password: "admin", name: "Ada", role: "Admin" },
  ]);
  const { handleAuth } = await import("../src/bus.mjs");
  const signedIn = await handleAuth(
    auth,
    "kebab.auth.signIn",
    Buffer.from(
      JSON.stringify({
        requestId: "r1",
        payload: { email: "ada@kebab.local", password: "admin" },
      }),
    ),
  );
  assert.equal(signedIn.ok, true);
  assert.deepEqual(signedIn.body.roles, ["Admin"]);
});
