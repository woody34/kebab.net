// Chooses the Better Auth database from the environment.
//
// MongoDB is the deployable store: Cloud Run instances are ephemeral and
// horizontally scaled, so auth state cannot live on a container's local disk.
// SQLite stays for `moon run dev` and the unit tests, where a file is simpler
// than a running Mongo.
import path from "node:path";
import fs from "node:fs";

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
