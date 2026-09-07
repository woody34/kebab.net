import express from "express";
import { betterAuth } from "better-auth";
import { bearer, jwt } from "better-auth/plugins";
import { toNodeHandler } from "better-auth/node";

export function createAuth(database, env = process.env) {
  const trusted = (env.BETTER_AUTH_TRUSTED_ORIGINS ?? "http://127.0.0.1:4200,http://localhost:4200,http://127.0.0.1:3000")
    .split(",")
    .map((origin) => origin.trim())
    .filter(Boolean);

  return betterAuth({
    secret: env.BETTER_AUTH_SECRET ?? "kebab-better-auth-dev-secret-change-me!!",
    baseURL: env.BETTER_AUTH_URL ?? "http://127.0.0.1:3301",
    database,
    trustedOrigins: trusted,
    emailAndPassword: {
      enabled: true,
      requireEmailVerification: false,
      // Demo accounts use "root" / "admin" / "reader" (see docker-compose.os.yml).
      minPasswordLength: 4,
    },
    user: {
      additionalFields: {
        role: { type: "string", defaultValue: "Reader", input: false, returned: true },
      },
    },
    plugins: [bearer(), jwt()],
  });
}

export async function seedUsers(auth, ctx, seed) {
  for (const account of seed) {
    const existing = await ctx.internalAdapter.findUserByEmail(account.email);
    if (existing?.user) {
      await ctx.internalAdapter.updateUserByEmail(account.email, {
        role: account.role ?? "Reader",
        name: account.name ?? account.email,
      });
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
      await ctx.internalAdapter.updateUserByEmail(account.email, {
        role: account.role ?? "Reader",
      });
    } catch (error) {
      console.warn("seed failed for", account.email, error);
    }
  }
}

// Only the Kysely-backed adapters have a schema to migrate. MongoDB is
// schemaless, and better-auth still exposes runMigrations on its context there
// -- it throws when called -- so the caller has to say, not the context.
export async function migrateAndSeed(auth, seed, { migrate = true } = {}) {
  const ctx = await auth.$context;
  if (migrate) {
    await ctx.runMigrations();
  }
  await seedUsers(auth, ctx, seed);
  return ctx;
}

export function createApp(auth) {
  const app = express();
  // Express 5 / path-to-regexp 8 reject unnamed wildcards (`/api/auth/*`).
  app.all("/api/auth/*splat", toNodeHandler(auth));
  app.get("/healthz", (_req, res) => res.json({ ok: true }));
  return app;
}
