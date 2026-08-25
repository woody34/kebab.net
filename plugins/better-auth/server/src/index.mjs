import Database from "better-sqlite3";
import fs from "node:fs";
import path from "node:path";
import { createApp, createAuth, migrateAndSeed } from "./server.mjs";

const dataDir = process.env.BETTER_AUTH_DATA_DIR ?? "/data";
fs.mkdirSync(dataDir, { recursive: true });
const database = new Database(path.join(dataDir, "auth.db"));
const seed = JSON.parse(process.env.BETTER_AUTH_SEED ?? "[]");

const auth = createAuth(database);
await migrateAndSeed(auth, seed);

const port = Number(process.env.PORT ?? 3301);
createApp(auth).listen(port, "0.0.0.0", () => {
  console.log(`kebab better-auth listening on ${port}`);
});
