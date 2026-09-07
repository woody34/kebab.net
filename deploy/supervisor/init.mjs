#!/usr/bin/env node
// PID 1 for the Cloud Run image. Reads the same deploy/services.json the systemd
// units are rendered from, so the two runtimes agree on order, probes, and the
// rule that an unhealthy stack is a stopped container.
//
// Cloud Run gives no cgroup delegation and no SYS_ADMIN, so systemd cannot be
// PID 1 there. This is the stand-in, not a general-purpose init.
import { spawn } from "node:child_process";
import { readFileSync, existsSync } from "node:fs";
import { loadStack, probeLeaves, probeCommand } from "../manifest.mjs";

const stack = process.env.KEBAB_STACK ?? "os";
const envFile = process.env.KEBAB_ENV_FILE ?? "/etc/kebab/env";
const libDir = process.env.KEBAB_LIB_DIR ?? "/usr/local/lib/kebab";
const manifest = process.env.KEBAB_MANIFEST;
const { services, order, watchdog } = manifest ? loadStack(stack, manifest) : loadStack(stack);

const log = (scope, message) => console.log(`[${scope}] ${message}`);
const logErr = (scope, message) => console.error(`[${scope}] ${message}`);

// ---------------------------------------------------------------- environment

/** Parse a systemd-style EnvironmentFile. Real env wins, so Cloud Run vars and
 *  Secret Manager mounts override the defaults baked into the image. */
function loadEnvFile(path) {
  if (!existsSync(path)) return {};
  const env = {};
  for (const raw of readFileSync(path, "utf8").split("\n")) {
    const line = raw.trim();
    if (!line || line.startsWith("#")) continue;
    const eq = line.indexOf("=");
    if (eq < 1) continue;
    let value = line.slice(eq + 1);
    if (value.length > 1 && /^(".*"|'.*')$/s.test(value)) value = value.slice(1, -1);
    env[line.slice(0, eq)] = value;
  }
  return env;
}

const baseEnv = { ...loadEnvFile(envFile), ...process.env };

// Cloud Run picks the ingress port and routes all traffic to it. Everything
// else stays on loopback, so only the ingress service needs rewiring.
const ingress = order.map((n) => services.get(n)).find((s) => s.ingress);
if (ingress) {
  const from = ingress.port;
  const to = Number(process.env.PORT) || from;
  if (to !== from) {
    ingress.port = to;
    for (const probe of probeLeaves(ingress.probe)) {
      if (probe.kind === "http") probe.url = probe.url.replace(`:${from}`, `:${to}`);
    }
    log("init", `ingress ${ingress.name} moved from :${from} to :${to} for Cloud Run`);
  }
  // Applied whichever port won, so the manifest stays the authority on how this
  // runtime is told where to bind. The supervisor never needs to know that the
  // ingress service happens to be ASP.NET.
  ingress.env = { ...(ingress.env ?? {}) };
  for (const [key, template] of Object.entries(ingress.portEnv ?? {})) {
    ingress.env[key] = template.replaceAll("${port}", String(to));
  }
}

// ------------------------------------------------------------------- children

const children = new Map();
let shuttingDown = false;

function start(service) {
  // Per-service env wins over the shared environment. Cloud Run sets PORT for
  // the ingress container; without this the auth sidecar would inherit it and
  // fight the API for the same port.
  const child = spawn(service.exec[0], service.exec.slice(1), {
    cwd: service.workingDir,
    env: { ...baseEnv, ...(service.env ?? {}) },
    stdio: ["ignore", "pipe", "pipe"],
  });

  const prefix = (stream, sink) => {
    let buffer = "";
    stream.on("data", (chunk) => {
      buffer += chunk;
      const lines = buffer.split("\n");
      buffer = lines.pop();
      for (const line of lines) sink(`kebab-${service.name}`, line);
    });
  };
  prefix(child.stdout, log);
  prefix(child.stderr, logErr);

  child.on("exit", (code, signal) => {
    children.delete(service.name);
    if (shuttingDown) return;
    die(`kebab-${service.name} exited (code=${code} signal=${signal})`);
  });

  children.set(service.name, child);
  return child;
}

/** Run one probe command. The probes are the same scripts systemd calls.
 *  Async on purpose: a blocking probe would stall the event loop and swallow
 *  the child's own stdout, which is exactly the output needed to explain a
 *  failed start. */
function runProbe(probe) {
  const [cmd, ...args] = probeCommand(probe, libDir);
  return new Promise((resolve) => {
    const child = spawn(cmd, args, { env: baseEnv, stdio: ["ignore", "pipe", "pipe"] });
    let output = "";
    child.stdout.on("data", (d) => (output += d));
    child.stderr.on("data", (d) => (output += d));
    const kill = setTimeout(() => child.kill("SIGKILL"), (probe.timeoutSec + 15) * 1000);
    child.on("exit", (code) => {
      clearTimeout(kill);
      // Only the last line matters: the probes retry in a loop and the earlier
      // lines are the same failure repeated.
      const lines = output.trim().split("\n");
      resolve({ ok: code === 0, output: lines.at(-1) ?? "" });
    });
    child.on("error", (error) => {
      clearTimeout(kill);
      resolve({ ok: false, output: `${cmd}: ${error.message}` });
    });
  });
}

// ------------------------------------------------------------------- lifecycle

function die(reason) {
  logErr("init", reason);
  logErr("init", "stack is unhealthy; stopping the container");
  stopAll("SIGTERM");
  process.exit(1);
}

function stopAll(signal) {
  shuttingDown = true;
  for (const name of [...order].reverse()) {
    const child = children.get(name);
    if (!child) continue;
    log("init", `stopping kebab-${name}`);
    try {
      child.kill(signal);
    } catch {
      /* already gone */
    }
  }
}

for (const signal of ["SIGTERM", "SIGINT"]) {
  process.on(signal, () => {
    log("init", `${signal} received, draining`);
    stopAll("SIGTERM");
    // Cloud Run allows 10s between SIGTERM and SIGKILL.
    setTimeout(() => process.exit(0), 8000).unref();
  });
}

// As PID 1 we inherit orphans, and Node cannot waitpid(-1) to reap them. None of
// the kebab services daemonise or fork, so nothing is orphaned in practice. Add a
// real init (tini) in front of this if that ever stops being true.

// ---------------------------------------------------------------------- start

log("init", `${stack} stack: ${order.join(" -> ")}`);

for (const name of order) {
  const service = services.get(name);
  log("init", `starting kebab-${name}: ${service.exec.join(" ")}`);
  start(service);

  for (const probe of probeLeaves(service.probe)) {
    const { ok, output } = await runProbe(probe);
    if (!ok) {
      // Give the child's own stderr a tick to reach the log before we exit.
      await new Promise((resolve) => setTimeout(resolve, 250));
      die(`kebab-${name} failed its ${probe.kind} probe: ${output || "no output"}`);
    }
  }
  log("init", `kebab-${name} is ready`);
}

log("init", "stack is healthy");

// ------------------------------------------------------------------- watchdog

const httpProbes = order.flatMap((name) =>
  probeLeaves(services.get(name).probe).filter((probe) => probe.kind === "http"),
);
const extraUrl = baseEnv.KEBAB_WATCHDOG_EXTRA_URL;
if (extraUrl) httpProbes.push({ kind: "http", url: extraUrl, timeoutSec: 2 });

const pollMs = Number(baseEnv.KEBAB_HEALTH_POLL_SECONDS ?? watchdog.pollSeconds) * 1000;
const failLimit = Number(baseEnv.KEBAB_HEALTH_FAIL_LIMIT ?? watchdog.failLimit);
let failures = 0;

let ticking = false;
setInterval(async () => {
  if (shuttingDown || ticking) return;
  ticking = true;
  try {
    const missing = order.filter((name) => !children.has(name));
    if (missing.length) return die(`not running: ${missing.join(", ")}`);

    // A liveness tick uses a short deadline, not the generous startup timeout.
    let failed = null;
    for (const probe of httpProbes) {
      if (!(await runProbe({ ...probe, timeoutSec: 2 })).ok) {
        failed = probe;
        break;
      }
    }
    if (!failed) {
      failures = 0;
      return;
    }

    failures += 1;
    logErr("watchdog", `${failed.url} failed (${failures}/${failLimit})`);
    if (failures >= failLimit) die(`${failed.url} is down`);
  } finally {
    ticking = false;
  }
}, pollMs);
