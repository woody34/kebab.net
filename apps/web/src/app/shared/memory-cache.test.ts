import assert from "node:assert/strict";
import { test } from "node:test";
import { MemoryCache } from "./memory-cache.ts";

function clock(start = 0) {
  let now = start;
  return {
    now: () => now,
    advance: (ms: number) => {
      now += ms;
    },
  };
}

test("get fetches once and serves the fresh value afterwards", async () => {
  const time = clock();
  const cache = new MemoryCache(1_000, time.now);
  let calls = 0;
  const fetcher = async () => {
    calls += 1;
    return `v${calls}`;
  };
  assert.equal(await cache.get("k", fetcher), "v1");
  assert.equal(await cache.get("k", fetcher), "v1");
  assert.equal(calls, 1);
  assert.deepEqual(cache.peek("k"), { value: "v1", fresh: true });
});

test("a stale entry is still peekable but get refetches", async () => {
  const time = clock();
  const cache = new MemoryCache(1_000, time.now);
  let calls = 0;
  const fetcher = async () => {
    calls += 1;
    return calls;
  };
  await cache.get("k", fetcher);
  time.advance(1_000);
  assert.deepEqual(cache.peek("k"), { value: 1, fresh: false });
  assert.equal(await cache.get("k", fetcher), 2);
  assert.equal(calls, 2);
});

test("concurrent gets share one in-flight fetch", async () => {
  const cache = new MemoryCache(1_000);
  let calls = 0;
  let release!: (value: string) => void;
  const fetcher = () => {
    calls += 1;
    return new Promise<string>((resolve) => {
      release = resolve;
    });
  };
  const first = cache.get("k", fetcher);
  const second = cache.get("k", fetcher);
  release("shared");
  assert.deepEqual(await Promise.all([first, second]), ["shared", "shared"]);
  assert.equal(calls, 1);
});

test("clear drops entries and ignores fetches that started before it", async () => {
  const cache = new MemoryCache(1_000);
  let release!: (value: string) => void;
  const slow = cache.get(
    "k",
    () =>
      new Promise<string>((resolve) => {
        release = resolve;
      }),
  );
  cache.clear();
  release("old");
  assert.equal(await slow, "old");
  assert.equal(cache.has("k"), false);
  assert.equal(cache.peek("k"), undefined);
});

test("a failed fetch is not cached and can be retried", async () => {
  const cache = new MemoryCache(1_000);
  let calls = 0;
  const fetcher = async () => {
    calls += 1;
    if (calls === 1) {
      throw new Error("boom");
    }
    return "ok";
  };
  await assert.rejects(cache.get("k", fetcher), /boom/);
  assert.equal(await cache.get("k", fetcher), "ok");
  assert.equal(calls, 2);
});
