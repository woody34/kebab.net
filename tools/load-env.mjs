import { existsSync, readFileSync } from "node:fs";
import { join } from "node:path";

export function parseDotEnv(text) {
  const values = {};
  for (const raw of text.split(/\r?\n/)) {
    const trimmed = raw.trim();
    if (trimmed.length === 0 || trimmed.startsWith("#")) {
      continue;
    }
    const eq = trimmed.indexOf("=");
    if (eq === -1) {
      throw new Error(`Malformed .env line: ${trimmed}`);
    }
    const key = trimmed.slice(0, eq).trim();
    values[key] = stripQuotes(trimmed.slice(eq + 1).trim());
  }
  return values;
}

export function loadDotEnvFile(path) {
  if (!existsSync(path)) {
    return {};
  }
  return parseDotEnv(readFileSync(path, "utf8"));
}

/**
 * Fill missing process.env keys from .env.example then .env.
 * Existing process env always wins. .env wins over .env.example.
 */
export function hydrateProcessEnv(kebabRoot) {
  const merged = {
    ...loadDotEnvFile(join(kebabRoot, ".env.example")),
    ...loadDotEnvFile(join(kebabRoot, ".env")),
  };
  for (const [key, value] of Object.entries(merged)) {
    if (process.env[key] == null || process.env[key] === "") {
      process.env[key] = value;
    }
  }
  return merged;
}

function stripQuotes(value) {
  return value.replace(/^'+/, "").replace(/'+$/, "").replace(/^"+/, "").replace(/"+$/, "");
}
