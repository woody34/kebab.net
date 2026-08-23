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

/** Polish is the ingest step; it posts unless explicitly disabled. */
export function shouldPolishIngest(): boolean {
  return process.env.KEBAB_DOCS_INGEST !== "0";
}

export function shouldPublish(): boolean {
  return process.env.KEBAB_DOCS_PUBLISH === "1";
}

/**
 * Kokoro device for Argo TTS.
 *
 * Default is `wasm` so polish does not load native `onnxruntime-node`, which
 * SIGSEGVs on Node 25 and when npm skipped that package's install scripts.
 * Set `KEBAB_TTS_DEVICE=cpu` to use native ONNX on a known-good Node 22 LTS.
 */
export function ttsDevice(): "cpu" | "wasm" {
  return process.env.KEBAB_TTS_DEVICE === "cpu" ? "cpu" : "wasm";
}

/** Operator text when a polish child dies inside native ONNX / Kokoro. */
export function polishChildCrashHint(
  signal: NodeJS.Signals | string | null | undefined,
): string | null {
  if (signal !== "SIGSEGV" && signal !== "SIGABRT") {
    return null;
  }
  const lines = [
    `Kokoro TTS crashed (${signal}) under Node ${process.version}.`,
    "Native onnxruntime-node (KEBAB_TTS_DEVICE=cpu) SIGSEGVs on Node 25 and when npm skipped that package's install scripts.",
    "Prefer Node 22 LTS. Leave KEBAB_TTS_DEVICE unset so polish uses WASM (the default).",
  ];
  if (process.env.KEBAB_TTS_DEVICE === "cpu") {
    lines.push("This run set KEBAB_TTS_DEVICE=cpu; unset it and retry.");
  }
  return lines.join("\n");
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
