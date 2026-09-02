#!/usr/bin/env node
import { spawn } from "node:child_process";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { hydrateProcessEnv } from "./load-env.mjs";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
hydrateProcessEnv(kebabRoot);

const apiUrl = (process.env.KEBAB_API_URL || "http://127.0.0.1:3000").replace(/\/$/, "");
const healthUrl = `${apiUrl}/api/health`;
const win = process.platform === "win32";

console.log(`Waiting for kebab API at ${healthUrl}`);
for (let attempt = 0; attempt < 180; attempt += 1) {
  if (await healthy()) {
    break;
  }
  if (attempt === 179) {
    console.log("kebab API was not reachable; starting the UI anyway");
  }
  await delay(1000);
}

const child = spawn(win ? "npm.cmd" : "npm", ["--prefix", "apps/web", "start"], {
  cwd: kebabRoot,
  stdio: "inherit",
  env: process.env,
  shell: win,
  windowsHide: true,
});
child.on("exit", (code) => process.exit(code ?? 1));

async function healthy() {
  try {
    return (await fetch(healthUrl)).ok;
  } catch {
    return false;
  }
}

function delay(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}
