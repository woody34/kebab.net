import assert from "node:assert/strict";
import { test } from "node:test";
import { loadStack, probeLeaves, probeCommand } from "../manifest.mjs";

test("both stacks start NATS first and the API last", () => {
  for (const stack of ["os", "ms"]) {
    const { order } = loadStack(stack);
    assert.equal(order[0], "nats", `${stack} must start the bus first`);
    assert.equal(order.at(-1), "api", `${stack} must start the API last`);
    for (const sidecar of ["data", "objects", "auth"]) {
      assert.ok(order.indexOf(sidecar) > order.indexOf("nats"));
      assert.ok(order.indexOf(sidecar) < order.indexOf("api"));
    }
  }
});

test("every dependency named in the manifest exists in its stack", () => {
  for (const stack of ["os", "ms"]) {
    const { services } = loadStack(stack);
    for (const service of services.values()) {
      for (const need of service.needs ?? []) {
        assert.ok(services.has(need), `${stack}: ${service.name} needs missing ${need}`);
      }
    }
  }
});

test("an unknown stack is rejected by name", () => {
  assert.throws(() => loadStack("nope"), /unknown stack "nope"/);
});

test("every service carries at least one probe, so nothing is assumed healthy", () => {
  for (const stack of ["os", "ms"]) {
    const { services } = loadStack(stack);
    for (const service of services.values()) {
      assert.ok(probeLeaves(service.probe).length > 0, `${stack}: ${service.name} has no probe`);
    }
  }
});

test("bus probe payloads survive as valid JSON on the command line", () => {
  const { services } = loadStack("os");
  const probe = probeLeaves(services.get("objects").probe).find((p) => p.kind === "bus");
  const [, subject, payload, timeout] = probeCommand(probe);
  assert.equal(subject, "kebab.objects.get");
  assert.deepEqual(JSON.parse(payload), { key: "sidecar-readiness" });
  assert.equal(timeout, "90");
});

test("the auth sidecar pins its own PORT so Cloud Run's PORT cannot reach it", () => {
  const { services } = loadStack("os");
  assert.equal(services.get("auth").env.PORT, "3301");
  assert.equal(services.get("api").ingress, true);
  assert.equal(services.get("auth").ingress, undefined);
});

test("exactly one service takes ingress in each stack", () => {
  for (const stack of ["os", "ms"]) {
    const { services } = loadStack(stack);
    const ingress = [...services.values()].filter((s) => s.ingress);
    assert.equal(ingress.length, 1, `${stack} must have one ingress service`);
  }
});
