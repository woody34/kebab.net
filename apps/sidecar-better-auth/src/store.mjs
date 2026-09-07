// Chooses the Better Auth database from the environment.
//
// MongoDB is the deployable store: Cloud Run instances are ephemeral and
// horizontally scaled, so auth state cannot live on a container's local disk.
// SQLite stays for `moon run dev` and the unit tests, where a file is simpler
// than a running Mongo.
import path from "node:path";
import fs from "node:fs";

/**
 * Better Auth owns these collections and creates no indexes for them, so every
 * sign-in collection-scans users and every authenticated request scans
 * sessions. Both grow with the tenant.
 *
 * Lookup indexes only, deliberately not unique: uniqueness is Better Auth's
 * own invariant, checked in its code, and a constraint the library does not
 * know about turns a handled duplicate into an unhandled write error. No TTL
 * on expiresAt either — an expired session it can still read is how it tells
 * the difference between expired and absent.
 */
async function ensureAuthIndexes(db) {
  await Promise.all([
    db.collection("user").createIndex({ email: 1 }),
    db.collection("session").createIndex({ token: 1 }),
    db.collection("session").createIndex({ userId: 1 }),
    db.collection("session").createIndex({ expiresAt: 1 }),
    db.collection("account").createIndex({ userId: 1 }),
    db.collection("account").createIndex({ providerId: 1, accountId: 1 }),
    db.collection("verification").createIndex({ identifier: 1 }),
    db.collection("verification").createIndex({ expiresAt: 1 }),
  ]);
}

export function storeKind(env = process.env) {
  return (env.KEBAB_AUTH_STORE ?? (env.KEBAB_MONGO_URL ? "mongodb" : "sqlite")).toLowerCase();
}

/** Returns { database, kind, migrate, close } ready to hand to createAuth. */
export async function openStore(env = process.env) {
  const kind = storeKind(env);

  if (kind === "mongodb") {
    const { MongoClient } = await import("mongodb");
    const { mongodbAdapter } = await import("better-auth/adapters/mongodb");
    const url = env.KEBAB_MONGO_URL;
    if (!url) throw new Error("KEBAB_AUTH_STORE=mongodb needs KEBAB_MONGO_URL");
    const client = new MongoClient(url);
    await client.connect();
    const db = client.db(env.KEBAB_AUTH_DATABASE ?? env.KEBAB_MONGO_DATABASE ?? "kebab");
    await ensureAuthIndexes(db);
    // Schemaless: there is nothing to migrate, and calling runMigrations throws.
    return { database: mongodbAdapter(db), kind, migrate: false, close: () => client.close() };
  }

  if (kind === "sqlite") {
    const { default: Database } = await import("better-sqlite3");
    const dir = env.BETTER_AUTH_DATA_DIR ?? "/data";
    fs.mkdirSync(dir, { recursive: true });
    const database = new Database(path.join(dir, "auth.db"));
    return { database, kind, migrate: true, close: () => database.close() };
  }

  throw new Error(`unknown KEBAB_AUTH_STORE "${kind}" (expected mongodb or sqlite)`);
}
