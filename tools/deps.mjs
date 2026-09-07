#!/usr/bin/env node
import { copyFileSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
const win = process.platform === "win32";
const action = process.argv[2] ?? "stop";

const stacks = {
  start: {
    file: "docker-compose.yml",
    envFile: ".env.compose",
    down: ["kebab-ms", "kebab-os", "kebab-mongodb", "kebab-prod-ms", "kebab-prod-os"],
    label: "In-memory stack is up. Copied .env.compose to .env.",
  },
  "start-ms": {
    file: "docker-compose-ms.yml",
    envFile: ".env.compose.ms",
    down: ["kebab", "kebab-os", "kebab-mongodb", "kebab-prod-ms", "kebab-prod-os"],
    label: "Microsoft stack is up. Copied .env.compose.ms to .env.",
  },
  "start-os": {
    file: "docker-compose.os.yml",
    envFile: ".env.compose.os",
    down: ["kebab", "kebab-ms", "kebab-mongodb", "kebab-prod-ms", "kebab-prod-os"],
    label: "Open stack is up. Copied .env.compose.os to .env.",
  },
  stop: {
    down: ["kebab", "kebab-ms", "kebab-os", "kebab-mongodb", "kebab-prod-ms", "kebab-prod-os"],
    label: "Stopped kebab, kebab-ms, kebab-os, kebab-prod-ms, and kebab-prod-os.",
  },
};

const stack = stacks[action];
if (!stack) {
  console.error(`Unknown deps action: ${action}`);
  process.exit(1);
}

for (const project of stack.down) {
  compose(["-p", project, "down", "--remove-orphans"], { ignore: true });
}

if (stack.file) {
  const status = compose(["-f", stack.file, "up", "-d", "--build", "--remove-orphans"]);
  if (status !== 0) {
    process.exit(status);
  }
  copyFileSync(join(kebabRoot, stack.envFile), join(kebabRoot, ".env"));
}

console.log(stack.label);

function compose(args, { ignore = false } = {}) {
  const result = spawnSync("docker", ["compose", ...args], {
    cwd: kebabRoot,
    stdio: ignore ? "ignore" : "inherit",
    shell: win,
    windowsHide: true,
  });
  if (result.error && !ignore) {
    console.error("docker compose failed. Install Docker Compose v2 (`docker compose`).");
    return 1;
  }
  return result.status ?? (ignore ? 0 : 1);
}
