import express from "express";
import { betterAuth } from "better-auth";
import { bearer, jwt } from "better-auth/plugins";
import Database from "better-sqlite3";
import { toNodeHandler } from "better-auth/node";
import fs from "node:fs";
import path from "node:path";

const dataDir = process.env.BETTER_AUTH_DATA_DIR ?? "/data";
fs.mkdirSync(dataDir, { recursive: true });
const database = new Database(path.join(dataDir, "auth.db"));

const seed = JSON.parse(process.env.BETTER_AUTH_SEED ?? "[]");
const trusted = (process.env.BETTER_AUTH_TRUSTED_ORIGINS ?? "http://127.0.0.1:4200,http://localhost:4200,http://127.0.0.1:3000")
  .split(",")
  .map((origin) => origin.trim())
  .filter(Boolean);

const auth = betterAuth({
  secret: process.env.BETTER_AUTH_SECRET ?? "kebab-better-auth-dev-secret-change-me!!",
  baseURL: process.env.BETTER_AUTH_URL ?? "http://127.0.0.1:3301",
  database,
  trustedOrigins: trusted,
  emailAndPassword: { enabled: true, requireEmailVerification: false },
  user: {
    additionalFields: {
      role: { type: "string", defaultValue: "Reader", input: false },
    },
  },
  plugins: [bearer(), jwt()],
});

async function seedUsers() {
  for (const account of seed) {
    const existing = database
      .prepare("SELECT id FROM user WHERE email = ?")
      .get(account.email);
    if (existing) {
      database.prepare("UPDATE user SET role = ?, name = ? WHERE email = ?").run(
        account.role ?? "Reader",
        account.name ?? account.email,
        account.email,
      );
      continue;
    }
    try {
      await auth.api.signUpEmail({
        body: {
          email: account.email,
          password: account.password,
          name: account.name ?? account.email,
        },
      });
      database.prepare("UPDATE user SET role = ? WHERE email = ?").run(
        account.role ?? "Reader",
        account.email,
      );
    } catch (error) {
      console.warn("seed failed for", account.email, error);
    }
  }
}

const app = express();
// Express 5 / path-to-regexp 8 reject unnamed wildcards (`/api/auth/*`).
app.all("/api/auth/*splat", toNodeHandler(auth));
app.get("/healthz", (_req, res) => res.json({ ok: true }));

const port = Number(process.env.PORT ?? 3301);
await seedUsers();
app.listen(port, "0.0.0.0", () => {
  console.log(`kebab better-auth listening on ${port}`);
});
