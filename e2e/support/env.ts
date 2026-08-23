import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..", "..");
const exampleEnv = loadDotEnvFile(join(kebabRoot, ".env.example"));
const localEnv = loadDotEnvFile(join(kebabRoot, ".env"));

export const kebabRootDir = kebabRoot;

export const apiUrl = setting("KEBAB_API_URL", "http://127.0.0.1:3000").replace(
  /\/$/,
  "",
);
export const uiUrl = setting("KEBAB_UI_URL", "http://127.0.0.1:4200").replace(
  /\/$/,
  "",
);
export const ingestToken = setting("KEBAB_INGEST_TOKEN", "dev-ingest-token");
export const publishToken = setting("KEBAB_PUBLISH_TOKEN", "dev-publish-token");
export const reviewerToken = setting("KEBAB_REVIEWER_TOKEN", "dev-reviewer");

const bundledDevTokens =
  '{"dev-reader":{"uid":"u1","name":"Rhea","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","name":"Rae","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","name":"Ada","email":"ada@kebab.local","password":"admin","roles":["Admin"]},"dev-root":{"uid":"u0","name":"Root","email":"root@kebab.local","password":"root","roles":["Root"]}}';

/** Same map the API uses: process env, then .env, then the Development built-in. */
export const accounts = accountsFromTokens(setting("KEBAB_DEV_TOKENS", bundledDevTokens));

export function accountsFromTokens(json: string): {
  reader: { email: string; password: string };
  reviewer: { email: string; password: string };
  admin: { email: string; password: string };
} {
  let parsed: Record<string, { email?: string; password?: string; roles?: string[] }>;
  try {
    parsed = JSON.parse(json) as typeof parsed;
  } catch {
    parsed = JSON.parse(bundledDevTokens) as typeof parsed;
  }
  const rows = Object.entries(parsed).map(([token, value]) => ({
    email: value.email ?? token,
    password: value.password ?? token,
    roles: value.roles ?? [],
  }));
  return {
    reader: pickAccount(rows, "Reader"),
    reviewer: pickAccount(rows, "Reviewer"),
    admin: pickAccount(rows, "Admin"),
  };
}

function pickAccount(
  rows: { email: string; password: string; roles: string[] }[],
  role: string,
): { email: string; password: string } {
  const match = rows.find((row) => row.roles.includes(role));
  if (!match) {
    throw new Error(`KEBAB_DEV_TOKENS has no account with role ${role}`);
  }
  return { email: match.email, password: match.password };
}

export function capturing(): boolean {
  return process.env.CAPTURE_DOCS === "1";
}

export function shouldIngest(): boolean {
  if (process.env.KEBAB_DOCS_INGEST === "0") {
    return false;
  }
  return capturing() || process.env.KEBAB_DOCS_INGEST === "1";
}

export function shouldPublish(): boolean {
  return process.env.KEBAB_DOCS_PUBLISH === "1";
}

export function setting(name: string, fallback: string): string {
  if (present(process.env[name])) {
    return process.env[name]!;
  }
  if (present(localEnv[name])) {
    return localEnv[name];
  }
  if (present(exampleEnv[name])) {
    return exampleEnv[name];
  }
  return fallback;
}

function present(value: string | undefined): boolean {
  return value != null && value !== "";
}

function loadDotEnvFile(path: string): Record<string, string> {
  if (!existsSync(path)) {
    return {};
  }
  const values: Record<string, string> = {};
  for (const raw of readFileSync(path, "utf8").split(/\r?\n/)) {
    const trimmed = raw.trim();
    if (trimmed.length === 0 || trimmed.startsWith("#")) {
      continue;
    }
    const eq = trimmed.indexOf("=");
    if (eq === -1) {
      continue;
    }
    const key = trimmed.slice(0, eq).trim();
    values[key] = trimmed
      .slice(eq + 1)
      .trim()
      .replace(/^['"]/, "")
      .replace(/['"]$/, "");
  }
  return values;
}
