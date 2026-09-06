import { existsSync, readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..", "..", "..");
const exampleEnv = loadDotEnvFile(join(kebabRoot, ".env.example"));
const localEnv = loadDotEnvFile(join(kebabRoot, ".env"));
hydrateProcessEnv({ ...exampleEnv, ...localEnv });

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

export type DocsAccount = {
  email: string;
  password: string;
  name: string;
  role: "Reader" | "Reviewer" | "Admin";
  token: string;
};

type TokenRow = {
  token: string;
  name: string;
  email: string;
  password: string;
  passwordProvided: boolean;
  roles: string[];
};

function parseTokenRows(json: string): TokenRow[] {
  const parsed = JSON.parse(unwrapEnvJson(json)) as Record<
    string,
    { name?: string; email?: string; password?: string; roles?: string[] }
  >;
  return Object.entries(parsed).map(([token, value]) => ({
    token,
    name: typeof value.name === "string" ? value.name : "",
    email: typeof value.email === "string" ? value.email : token,
    password: typeof value.password === "string" ? value.password : token,
    passwordProvided: typeof value.password === "string",
    roles: value.roles ?? [],
  }));
}

function unwrapEnvJson(json: string): string {
  let text = json.trim();
  if (
    (text.startsWith("'") && text.endsWith("'")) ||
    (text.startsWith('"') && text.endsWith('"'))
  ) {
    text = text.slice(1, -1).trim();
  }
  return text;
}

const bundledRows = parseTokenRows(bundledDevTokens);

export function accountsFromTokens(json: string): {
  reader: DocsAccount;
  reviewer: DocsAccount;
  admin: DocsAccount;
} {
  let rows: TokenRow[];
  try {
    rows = parseTokenRows(json);
  } catch {
    rows = bundledRows;
  }
  return {
    reader: resolveAccount(rows, "Reader"),
    reviewer: resolveAccount(rows, "Reviewer"),
    admin: resolveAccount(rows, "Admin"),
  };
}

/** Same map the API uses: process env, then .env, then the Development built-in. */
export const accounts = accountsFromTokens(setting("KEBAB_DEV_TOKENS", bundledDevTokens));

function resolveAccount(rows: TokenRow[], role: DocsAccount["role"]): DocsAccount {
  const fallback = bundledRows.find((row) => row.roles.includes(role));
  if (!fallback) {
    throw new Error(`KEBAB_DEV_TOKENS has no account with role ${role}`);
  }
  const row = rows.find((candidate) => candidate.roles.includes(role)) ?? fallback;
  const email = looksLikeEmail(row.email) ? row.email : fallback.email;
  const password =
    row.passwordProvided || looksLikeEmail(row.email) ? row.password : fallback.password;
  return {
    token: row.token,
    name: row.name || fallback.name,
    email,
    password,
    role,
  };
}

function looksLikeEmail(value: string): boolean {
  return value.includes("@");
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
 * Node's Transformers.js / kokoro-js accept `cpu` (and sometimes coreml /
 * webgpu). `wasm` is a browser device — passing it here fails with
 * `Unsupported device: "wasm"`. Native onnxruntime-node still SIGSEGVs on
 * Node 25, and on any Node when two copies of @huggingface/transformers load
 * two ONNX Runtime dylibs into one process; prefer Node 22 LTS. Set `KEBAB_TTS_DEVICE=wasm` only to force
 * a retry-to-cpu experiment against a WASM-capable runtime.
 */
export function ttsDevice(): "cpu" | "wasm" {
  return process.env.KEBAB_TTS_DEVICE === "wasm" ? "wasm" : "cpu";
}

export function isUnsupportedTtsDeviceError(error: unknown): boolean {
  const message = error instanceof Error ? error.message : String(error);
  return /Unsupported device:/i.test(message);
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
    "Most often the dependency tree has two copies of @huggingface/transformers (Argo's Whisper and kokoro-js), so two native onnxruntime-node dylibs load into one process and corrupt each other.",
    "Check npm --prefix apps/e2e ls @huggingface/transformers --all: it must report exactly one copy, held there by the `overrides` entry in apps/e2e/package.json.",
    "Native onnxruntime-node also SIGSEGVs on Node 25 and when npm skipped that package's install scripts.",
    "Prefer Node 22 LTS. Re-run npm --prefix apps/e2e install with scripts enabled so the ONNX binding is built.",
  ];
  const major = Number.parseInt(process.versions.node, 10);
  if (Number.isFinite(major) && major >= 25) {
    lines.push("This Node version is 25+; switch to Node 22 LTS and retry.");
  }
  return lines.join("\n");
}

export function setting(name: string, fallback: string): string {
  if (present(process.env[name])) {
    return process.env[name]!;
  }
  return fallback;
}

/** Fill missing process.env keys so Playwright, polish, and ingest see .env. */
function hydrateProcessEnv(values: Record<string, string>): void {
  for (const [key, value] of Object.entries(values)) {
    if (!present(process.env[key])) {
      process.env[key] = value;
    }
  }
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
