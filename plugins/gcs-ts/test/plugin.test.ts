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
