#!/usr/bin/env node
/**
 * Windows-safe docs-capture. Loads .env (then .env.example) into
 * process.env, keeps a running API alive through Argo polish, captures
 * Playwright how-tos, and ingests the polished zips.
 */
import { spawn, spawnSync } from "node:child_process";
import { createWriteStream } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { hydrateProcessEnv } from "./load-env.mjs";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
hydrateProcessEnv(kebabRoot);

process.env.CAPTURE_DOCS ??= "1";
process.env.KEBAB_DOCS_PUBLISH ??= "1";

const apiUrl = (process.env.KEBAB_API_URL || "http://127.0.0.1:3000").replace(/\/$/, "");
const healthUrl = `${apiUrl}/api/health`;
const logPath = join(tmpdir(), "kebab-docs-api.log");
const win = process.platform === "win32";

let apiChild = null;
let startedApi = false;

async function main() {
  startedApi = await ensureApi();
  try {
    run(npmBin(), ["--prefix", "apps/web", "install"]);
    run(npmBin(), ["--prefix", "apps/e2e", "install"]);
    run(npmBin(), ["--prefix", "apps/e2e", "exec", "--", "playwright", "install", "chromium"]);
    run(npmBin(), ["--prefix", "apps/e2e", "test"]);
    // `npm run capture` sets cwd to apps/e2e (loads playwright.config.ts). `npm exec
    // playwright test` from the repo root would also discover plugin tests.
    run(npmBin(), ["--prefix", "apps/e2e", "run", "capture"], {
      CAPTURE_DOCS: "1",
    });
    run(npmBin(), ["--prefix", "apps/e2e", "run", "polish"]);
  } finally {
    stopApi();
  }
}

async function ensureApi() {
  if (await healthy()) {
    console.log(`Using kebab API at ${healthUrl}`);
    return false;
  }
  console.log(`Starting kebab API for capture + polish at ${apiUrl}`);
  const log = createWriteStream(logPath, { flags: "w" });
  apiChild = spawn(
    "dotnet",
    ["run", "--project", "src/Kebab.Api", "--framework", "net10.0", "--no-launch-profile"],
    {
      cwd: kebabRoot,
      env: {
        ...process.env,
        ASPNETCORE_ENVIRONMENT: "Development",
        ASPNETCORE_URLS: apiUrl,
      },
      stdio: ["ignore", log, log],
      windowsHide: true,
    },
  );
  for (let attempt = 0; attempt < 90; attempt += 1) {
    if (await healthy()) {
      return true;
    }
    if (apiChild.exitCode != null) {
      throw new Error(
        `kebab API exited before becoming healthy. Last log: ${logPath}`,
      );
    }
    await delay(1000);
  }
  throw new Error(`kebab API did not become healthy at ${apiUrl}. Last log: ${logPath}`);
}

async function healthy() {
  try {
    const response = await fetch(healthUrl);
    return response.ok;
  } catch {
    return false;
  }
}

function stopApi() {
  if (!startedApi || apiChild == null || apiChild.exitCode != null) {
    return;
  }
  if (win && apiChild.pid) {
    spawnSync("taskkill", ["/pid", String(apiChild.pid), "/T", "/F"], {
      stdio: "ignore",
      windowsHide: true,
    });
    return;
  }
  apiChild.kill("SIGTERM");
}

function npmBin() {
  return win ? "npm.cmd" : "npm";
}

function run(command, args, extraEnv = {}) {
  const result = spawnSync(command, args, {
    cwd: kebabRoot,
    stdio: "inherit",
    env: { ...process.env, ...extraEnv },
    shell: win,
    windowsHide: true,
  });
  if (result.status !== 0) {
    process.exit(result.status ?? 1);
  }
}

function delay(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function shutdown() {
  stopApi();
  process.exit(1);
}

process.on("SIGINT", shutdown);
process.on("SIGTERM", shutdown);

main().catch((error) => {
  console.error(error instanceof Error ? error.message : error);
  stopApi();
  process.exit(1);
});
