#!/usr/bin/env node
// Render deploy/services.json into systemd units.
// Usage: node deploy/render-systemd.mjs <stack> <out-dir> [--check]
import { mkdirSync, readFileSync, writeFileSync, existsSync } from "node:fs";
import { join } from "node:path";
import { loadStack, probeLeaves, probeCommand } from "./manifest.mjs";

// systemd applies shell-like quoting to Exec= lines, so a bare {"k":"v"} payload
// would arrive at the probe as {k:v}. Single-quote anything with a metacharacter.
function systemdArg(arg) {
  if (!/[\s"'\\$%]/.test(arg)) return arg;
  if (arg.includes("'")) {
    return `"${arg.replace(/([\\"$`])/g, "\\$1")}"`;
  }
  return `'${arg}'`;
}

const systemdCommand = (argv) => argv.map(systemdArg).join(" ");

const [stack, outDir, ...flags] = process.argv.slice(2);
if (!stack || !outDir) {
  console.error("usage: render-systemd.mjs <stack> <out-dir> [--check]");
  process.exit(2);
}
const check = flags.includes("--check");

const { services, order, watchdog } = loadStack(stack);
const unitOf = (name) => `kebab-${name}.service`;

function serviceUnit(service) {
  const needs = (service.needs ?? []).map(unitOf);
  const before = order
    .filter((other) => (services.get(other).needs ?? []).includes(service.name))
    .map(unitOf);

  const unit = [`[Unit]`, `Description=${service.description}`];
  if (needs.length) {
    // BindsTo propagates a dependency's death; Requires+After orders startup.
    unit.push(`After=${needs.join(" ")}`, `Requires=${needs.join(" ")}`, `BindsTo=${needs.join(" ")}`);
  }
  if (before.length) unit.push(`Before=${before.join(" ")}`);
  unit.push(`PartOf=kebab.target`, ``);

  const svc = [`[Service]`, `Type=simple`, `User=${service.user}`, `Group=${service.group}`];
  if (service.workingDir) svc.push(`WorkingDirectory=${service.workingDir}`);
  svc.push(`EnvironmentFile=${service.envFile}`);
  // Environment= is applied after EnvironmentFile=, so these win.
  for (const [key, value] of Object.entries(service.env ?? {})) {
    svc.push(`Environment=${systemdArg(`${key}=${value}`)}`);
  }
  svc.push(`ExecStart=${service.exec.join(" ")}`);
  for (const probe of probeLeaves(service.probe)) {
    svc.push(`ExecStartPost=${systemdCommand(probeCommand(probe))}`);
  }
  svc.push(
    // Restart=no + FailureAction=exit is the whole health contract: a dead unit
    // takes PID 1 down, so an unhealthy container is a stopped container.
    `Restart=no`,
    `FailureAction=exit`,
    `FailureActionExitStatus=1`,
    `TimeoutStartSec=${service.startTimeoutSec}`,
    `TimeoutStopSec=${service.stopTimeoutSec}`,
    `StandardOutput=journal+console`,
    `StandardError=journal+console`,
    `SyslogIdentifier=kebab-${service.name}`,
    ``,
  );

  return [...unit, ...svc, `[Install]`, `WantedBy=multi-user.target`, ``].join("\n");
}

function watchdogUnit() {
  return [
    `[Unit]`,
    `Description=Kebab health watchdog`,
    `After=kebab-api.service`,
    `Wants=kebab-api.service`,
    ``,
    `[Service]`,
    `Type=simple`,
    `EnvironmentFile=/etc/kebab/env`,
    `Environment=KEBAB_STACK=${stack}`,
    `ExecStart=/usr/local/lib/kebab/watchdog.sh`,
    `Restart=no`,
    `FailureAction=exit`,
    `FailureActionExitStatus=1`,
    `TimeoutStartSec=${watchdog.startupTimeoutSec + 30}`,
    `StandardOutput=journal+console`,
    `StandardError=journal+console`,
    `SyslogIdentifier=kebab-watchdog`,
    ``,
    `[Install]`,
    `WantedBy=multi-user.target`,
    ``,
  ].join("\n");
}

function targetUnit() {
  const units = [...order.map(unitOf), "kebab-watchdog.service"];
  return [
    `[Unit]`,
    `Description=Kebab production stack`,
    `Requires=${units.join(" ")}`,
    `After=kebab-watchdog.service`,
    ``,
    `[Install]`,
    `WantedBy=multi-user.target`,
    ``,
  ].join("\n");
}

// The MS image ships no Node runtime, so the watchdog is bash and reads this
// generated plan instead of the manifest. Unit liveness covers every service;
// HTTP probes are re-run each tick. Bus probes are startup-only -- they prove a
// sidecar answered once, and re-issuing them every tick would spawn the NATS CLI
// on a loop for no extra signal.
function healthPlan() {
  const urls = order.flatMap((name) =>
    probeLeaves(services.get(name).probe)
      .filter((probe) => probe.kind === "http")
      .map((probe) => probe.url),
  );
  return [
    `KEBAB_STACK=${stack}`,
    `KEBAB_UNITS=(${order.map(unitOf).join(" ")})`,
    `KEBAB_PROBE_URLS=(${urls.map((url) => `"${url}"`).join(" ")})`,
    `KEBAB_HEALTH_POLL_SECONDS=\${KEBAB_HEALTH_POLL_SECONDS:-${watchdog.pollSeconds}}`,
    `KEBAB_HEALTH_FAIL_LIMIT=\${KEBAB_HEALTH_FAIL_LIMIT:-${watchdog.failLimit}}`,
    `KEBAB_HEALTH_STARTUP_TIMEOUT=\${KEBAB_HEALTH_STARTUP_TIMEOUT:-${watchdog.startupTimeoutSec}}`,
    ``,
  ].join("\n");
}

const banner = `# Generated from deploy/services.json by deploy/render-systemd.mjs. Do not edit.\n`;
const rendered = new Map([
  ...order.map((name) => [unitOf(name), serviceUnit(services.get(name))]),
  ["kebab-watchdog.service", watchdogUnit()],
  ["kebab.target", targetUnit()],
  ["health-plan.sh", healthPlan()],
]);

let drift = 0;
mkdirSync(outDir, { recursive: true });
for (const [file, body] of rendered) {
  const path = join(outDir, file);
  const content = banner + body;
  if (check) {
    const current = existsSync(path) ? readFileSync(path, "utf8") : "";
    if (current !== content) {
      console.error(`drift: ${path} does not match deploy/services.json`);
      drift += 1;
    }
    continue;
  }
  writeFileSync(path, content);
  console.log(`wrote ${path}`);
}

if (check && drift) {
  console.error(`\n${drift} unit(s) out of date. Run: ./deploy/render-systemd.sh`);
  process.exit(1);
}
