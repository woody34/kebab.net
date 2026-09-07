// Drives deploy/supervisor/init.mjs as a real process against a stub stack, so
// the Cloud Run runtime is tested rather than assumed.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { test } from "node:test";

const INIT = fileURLToPath(new URL("../supervisor/init.mjs", import.meta.url));
// The probes under test are the ones the image ships, not stand-ins.
const LIB = fileURLToPath(new URL("../common/scripts", import.meta.url));

/** A trivial service: an HTTP server on $STUB_PORT that can be told to go sick. */
const STUB = `#!/usr/bin/env node
import http from "node:http";
const port = Number(process.env.STUB_PORT);
let healthy = true;
if (process.env.STUB_SICK_AFTER_MS) {
  setTimeout(() => { healthy = false; }, Number(process.env.STUB_SICK_AFTER_MS));
}
if (process.env.STUB_EXIT_AFTER_MS) {
  setTimeout(() => process.exit(3), Number(process.env.STUB_EXIT_AFTER_MS));
}
console.log("stub " + process.env.STUB_NAME + " up on " + port);
http.createServer((_q, s) => {
  s.writeHead(healthy ? 200 : 500).end(healthy ? "ok" : "sick");
}).listen(port, "127.0.0.1");
`;

// Each test gets its own port block. A leaked stub from an earlier test would
// otherwise take the port and make the next one fail for the wrong reason.
let portBase = 39200;

async function scaffold(t, { overrides = {}, env = {} } = {}) {
  const base = (portBase += 10);
  const dir = await mkdtemp(path.join(tmpdir(), "kebab-sup-"));
  t.after(() => rm(dir, { recursive: true, force: true }));

  const bin = path.join(dir, "bin");
  await mkdir(bin, { recursive: true });
  await writeFile(path.join(bin, "stub.mjs"), STUB);

  const stub = (name, port, extra = {}) => ({
    description: `stub ${name}`,
    exec: [process.execPath, path.join(bin, "stub.mjs")],
    env: { STUB_PORT: String(port), STUB_NAME: name, ...(extra.env ?? {}) },
    needs: extra.needs ?? [],
    startTimeoutSec: 20,
    probe: { kind: "http", url: `http://127.0.0.1:${port}/`, timeoutSec: 10 },
    ...(extra.spec ?? {}),
  });

  const ports = { bus: base + 1, side: base + 2, api: base + 3 };
  const manifest = {
    version: 1,
    defaults: { envFile: path.join(dir, "env"), startTimeoutSec: 20, stopTimeoutSec: 5 },
    common: {},
    stacks: {
      test: {
        bus: stub("bus", ports.bus, overrides.bus),
        side: stub("side", ports.side, { needs: ["bus"], ...overrides.side }),
        api: stub("api", ports.api, {
          needs: ["side"],
          spec: { ingress: true, port: ports.api, portEnv: { STUB_PORT: "${port}" } },
          ...overrides.api,
        }),
      },
    },
    watchdog: { pollSeconds: 1, failLimit: 2, startupTimeoutSec: 30 },
  };
  const manifestPath = path.join(dir, "services.json");
  await writeFile(manifestPath, JSON.stringify(manifest));
  await writeFile(path.join(dir, "env"), "KEBAB_FROM_ENV_FILE=yes\n");

  const child = spawn(process.execPath, [INIT], {
    env: {
      ...process.env,
      KEBAB_STACK: "test",
      KEBAB_MANIFEST: manifestPath,
      KEBAB_LIB_DIR: LIB,
      KEBAB_ENV_FILE: path.join(dir, "env"),
      PORT: "",
      ...env,
    },
    stdio: ["ignore", "pipe", "pipe"],
    detached: true,
  });
  t.after(() => {
    try {
      process.kill(-child.pid, "SIGKILL");
    } catch {
      /* the group is already gone */
    }
  });

  let out = "";
  child.stdout.on("data", (d) => (out += d));
  child.stderr.on("data", (d) => (out += d));
  return { child, ports, output: () => out };
}

const exited = (child) =>
  new Promise((resolve) => child.on("exit", (code) => resolve(code)));

const waitFor = async (predicate, ms = 25000) => {
  const deadline = Date.now() + ms;
  while (Date.now() < deadline) {
    if (predicate()) return true;
    await new Promise((r) => setTimeout(r, 100));
  }
  return false;
};

test("starts services in dependency order and reports a healthy stack", async (t) => {
  const { output } = await scaffold(t);
  assert.ok(await waitFor(() => output().includes("stack is healthy")), output());

  const log = output();
  const at = (name) => log.indexOf(`starting kebab-${name}`);
  assert.ok(at("bus") < at("side"), "bus must start before side");
  assert.ok(at("side") < at("api"), "side must start before api");
  // Each service is proved ready before the next one is launched.
  assert.ok(log.indexOf("kebab-bus is ready") < at("side"));
  assert.ok(log.indexOf("kebab-side is ready") < at("api"));
});

test("a service that dies takes the container down with a non-zero exit", async (t) => {
  const { child, output } = await scaffold(t, {
    overrides: { side: { env: { STUB_EXIT_AFTER_MS: "2500" } } },
  });
  assert.ok(await waitFor(() => output().includes("stack is healthy")), output());

  const code = await exited(child);
  assert.equal(code, 1, "an unhealthy stack must exit non-zero");
  assert.match(output(), /kebab-side exited/);
  assert.match(output(), /stack is unhealthy; stopping the container/);
});

test("a service that goes sick trips the watchdog after the failure limit", async (t) => {
  const { child, output } = await scaffold(t, {
    overrides: { api: { env: { STUB_SICK_AFTER_MS: "2500" } } },
  });
  assert.ok(await waitFor(() => output().includes("stack is healthy")), output());

  const code = await exited(child);
  assert.equal(code, 1);
  assert.match(output(), /failed \(1\/2\)/);
  assert.match(output(), /failed \(2\/2\)/);
});

test("a service that never answers its probe fails startup instead of hanging", async (t) => {
  const { child, output } = await scaffold(t, {
    // A port the stub does not listen on, so the probe can never pass.
    overrides: { side: { spec: { probe: { kind: "http", url: "http://127.0.0.1:39999/", timeoutSec: 3 } } } },
  });
  const code = await exited(child);
  assert.equal(code, 1);
  assert.match(output(), /kebab-side failed its http probe/);
  assert.doesNotMatch(output(), /starting kebab-api/, "the API must not start behind a failed sidecar");
});

test("Cloud Run's PORT moves the ingress service and leaves the sidecars alone", async (t) => {
  const runPort = 39555;
  const { ports, output } = await scaffold(t, { env: { PORT: String(runPort) } });
  assert.ok(await waitFor(() => output().includes("stack is healthy")), output());
  assert.ok(output().includes(`ingress api moved from :${ports.api} to :${runPort}`), output());
  // The sidecar keeps its own port rather than inheriting Cloud Run's.
  assert.ok(output().includes(`stub side up on ${ports.side}`), output());
  assert.ok(output().includes(`stub api up on ${runPort}`), output());
});

test("SIGTERM drains without reporting the stack as unhealthy", async (t) => {
  const { child, output } = await scaffold(t);
  assert.ok(await waitFor(() => output().includes("stack is healthy")), output());

  child.kill("SIGTERM");
  const code = await exited(child);
  assert.equal(code, 0, "a requested shutdown is not a failure");
  assert.match(output(), /SIGTERM received, draining/);
  assert.doesNotMatch(output(), /stack is unhealthy/);
});
