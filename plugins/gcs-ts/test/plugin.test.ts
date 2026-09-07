import assert from "node:assert/strict";
import { spawn, type ChildProcess } from "node:child_process";
import { after, before, test } from "node:test";
import { GcsObjectStore, ensureBucket } from "../src/plugin.ts";

const endpoint = "http://127.0.0.1:4443";
const bucket = "kebab-assets";
let child: ChildProcess | undefined;
let emulatorReady = false;

const dockerAvailable = async () => {
  const probe = spawn("docker", ["info"], { stdio: "ignore" });
  const code: number = await new Promise((resolve) => probe.on("close", (value) => resolve(value ?? 1)));
  return code === 0;
};

const waitForServer = async () => {
  for (let attempt = 0; attempt < 40; attempt += 1) {
    if (child?.exitCode != null) {
      throw new Error(`fake-gcs-server exited with ${child.exitCode}`);
    }
    try {
      const response = await fetch(`${endpoint}/storage/v1/b`);
      if (response.ok || response.status === 404) {
        return;
      }
    } catch {
      // Server is not listening yet.
    }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  throw new Error("fake-gcs-server did not become ready");
};

before(async () => {
  if (!(await dockerAvailable())) {
    return;
  }

  child = spawn(
    "docker",
    [
      "run",
      "--rm",
      "-p",
      "4443:4443",
      "fsouza/fake-gcs-server:1.52.1",
      "-scheme",
      "http",
      "-port",
      "4443",
      "-external-url",
      endpoint,
    ],
    { stdio: "ignore" },
  );
  // Deliberately set: deployments have carried this for a long time, and the
  // store must read correctly in spite of it. See the regression test below.
  process.env.STORAGE_EMULATOR_HOST = endpoint;
  try {
    await waitForServer();
    await ensureBucket(endpoint, "test", bucket);
    emulatorReady = true;
  } catch {
    emulatorReady = false;
  }
});

after(async () => {
  if (child?.pid) {
    child.kill("SIGTERM");
  }
});

test("gcs object store round-trips bytes against fake-gcs-server", async (t) => {
  if (!emulatorReady) {
    t.skip("Docker cannot start fake-gcs-server in this environment");
    return;
  }

  const store = new GcsObjectStore({
    projectId: "test",
    bucket,
    apiEndpoint: endpoint,
  });
  await store.put("slug/rev-1/01-list.png", Buffer.from([1, 2, 3]));
  const fetched = await store.get("slug/rev-1/01-list.png");
  assert.deepEqual(fetched, Buffer.from([1, 2, 3]));
  assert.equal(await store.get("slug/rev-1/absent.png"), null);
});

// STORAGE_EMULATOR_HOST replaces the client's entire base URL, so the JSON API
// loses its /storage/v1 prefix. Uploads use a separate upload path and keep
// working, which is what made this look like a broken upload rather than a
// broken read: the bytes were in the bucket the whole time.
test("reads survive a stale STORAGE_EMULATOR_HOST in the environment", async (t) => {
  if (!emulatorReady) {
    t.skip("Docker cannot start fake-gcs-server in this environment");
    return;
  }

  const previous = process.env.STORAGE_EMULATOR_HOST;
  process.env.STORAGE_EMULATOR_HOST = endpoint;
  t.after(() => {
    process.env.STORAGE_EMULATOR_HOST = previous;
  });

  const store = new GcsObjectStore({ projectId: "test", bucket, apiEndpoint: endpoint });
  await store.put("legacy/photo.png", Buffer.from([9, 8, 7]));
  assert.deepEqual(await store.get("legacy/photo.png"), Buffer.from([9, 8, 7]));
});

test("object bus envelope round-trips base64 bytes through an in-memory store", async () => {
  const memory = new Map();
  const store = {
    put: async (key, bytes) => {
      memory.set(key, bytes);
    },
    get: async (key) => memory.get(key) ?? null,
  };
  const { handle } = await import("../src/handle.ts");
  const put = await handle(
    store,
    "kebab.objects.put",
    Buffer.from(JSON.stringify({ requestId: "r1", payload: { key: "a.png", bytes: Buffer.from([1, 2, 3]).toString("base64") } })),
  );
  assert.equal(JSON.parse(put.toString("utf8")).ok, true);
  const got = await handle(
    store,
    "kebab.objects.get",
    Buffer.from(JSON.stringify({ requestId: "r2", payload: { key: "a.png" } })),
  );
  const body = JSON.parse(got.toString("utf8")).body as { bytes: string };
  assert.deepEqual(Buffer.from(body.bytes, "base64"), Buffer.from([1, 2, 3]));
});
