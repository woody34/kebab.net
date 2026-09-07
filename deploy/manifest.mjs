// Shared reader for deploy/services.json. No dependencies: this runs both in the
// build (rendering systemd units) and as PID 1 inside the Cloud Run image.
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";

const MANIFEST = fileURLToPath(new URL("./services.json", import.meta.url));

/** Merge the common services with one stack's services and resolve defaults. */
export function loadStack(stack, manifestPath = MANIFEST) {
  const manifest = JSON.parse(readFileSync(manifestPath, "utf8"));
  const overlay = manifest.stacks[stack];
  if (!overlay) {
    const known = Object.keys(manifest.stacks).join(", ");
    throw new Error(`unknown stack "${stack}" (known: ${known})`);
  }

  const merged = { ...manifest.common, ...overlay };
  const services = new Map();
  for (const [name, spec] of Object.entries(merged)) {
    if (name.startsWith("$")) continue;
    services.set(name, { name, ...manifest.defaults, ...spec });
  }

  validate(services);
  return { stack, services, order: topoSort(services), watchdog: manifest.watchdog };
}

function validate(services) {
  for (const service of services.values()) {
    for (const need of service.needs ?? []) {
      if (!services.has(need)) {
        throw new Error(`${service.name} needs "${need}", which is not in this stack`);
      }
    }
  }
}

/** Start order: every dependency before its dependents. Throws on a cycle. */
function topoSort(services) {
  const order = [];
  const state = new Map();

  const visit = (name, trail) => {
    if (state.get(name) === "done") return;
    if (state.get(name) === "visiting") {
      throw new Error(`dependency cycle: ${[...trail, name].join(" -> ")}`);
    }
    state.set(name, "visiting");
    for (const need of services.get(name).needs ?? []) {
      visit(need, [...trail, name]);
    }
    state.set(name, "done");
    order.push(name);
  };

  for (const name of [...services.keys()].sort()) visit(name, []);
  return order;
}

/** Flatten a probe into the leaf probes that all have to pass. */
export function probeLeaves(probe) {
  if (!probe) return [];
  return probe.kind === "all" ? probe.probes.flatMap(probeLeaves) : [probe];
}

/** The argv that checks one leaf probe. Shared by systemd and the supervisor. */
export function probeCommand(probe, libDir = "/usr/local/lib/kebab") {
  if (probe.kind === "http") {
    return [`${libDir}/wait-http.sh`, probe.url, String(probe.timeoutSec)];
  }
  if (probe.kind === "bus") {
    return [
      `${libDir}/wait-bus.sh`,
      probe.subject,
      JSON.stringify(probe.payload ?? {}),
      String(probe.timeoutSec),
    ];
  }
  throw new Error(`unsupported probe kind "${probe.kind}"`);
}
