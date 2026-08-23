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

export const accounts = {
  reader: { email: "rhea@kebab.local", password: "reader" },
  reviewer: { email: "rae@kebab.local", password: "reviewer" },
  admin: { email: "ada@kebab.local", password: "admin" },
} as const;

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
