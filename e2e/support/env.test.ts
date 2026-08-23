import { test } from "node:test";
import assert from "node:assert/strict";
import { accountsFromTokens, polishChildCrashHint, ttsDevice } from "./env.ts";

test("accountsFromTokens reads email and password from the static map", () => {
  const accounts = accountsFromTokens(
    '{"dev-reader":{"uid":"u1","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","email":"ada@kebab.local","password":"admin","roles":["Admin"]}}',
  );
  assert.deepEqual(accounts.reader, {
    email: "rhea@kebab.local",
    password: "reader",
  });
  assert.deepEqual(accounts.reviewer, {
    email: "rae@kebab.local",
    password: "reviewer",
  });
});

test("accountsFromTokens falls back to the token name when password is omitted", () => {
  const accounts = accountsFromTokens(
    '{"dev-reader":{"uid":"u1","email":"rhea@kebab.local","roles":["Reader"]},"dev-reviewer":{"uid":"u2","email":"rae@kebab.local","roles":["Reviewer"]},"dev-admin":{"uid":"u3","email":"ada@kebab.local","roles":["Admin"]}}',
  );
  assert.equal(accounts.reader.password, "dev-reader");
  assert.equal(accounts.reviewer.password, "dev-reviewer");
});

test("ttsDevice defaults to wasm so polish does not load native onnxruntime-node", () => {
  withEnv("KEBAB_TTS_DEVICE", undefined, () => {
    assert.equal(ttsDevice(), "wasm");
  });
});

test("ttsDevice is cpu only when KEBAB_TTS_DEVICE=cpu", () => {
  withEnv("KEBAB_TTS_DEVICE", "cpu", () => {
    assert.equal(ttsDevice(), "cpu");
  });
  withEnv("KEBAB_TTS_DEVICE", "wasm", () => {
    assert.equal(ttsDevice(), "wasm");
  });
  withEnv("KEBAB_TTS_DEVICE", "webgpu", () => {
    assert.equal(ttsDevice(), "wasm");
  });
});

test("polishChildCrashHint explains SIGSEGV from native Kokoro", () => {
  assert.equal(polishChildCrashHint(null), null);
  assert.equal(polishChildCrashHint("SIGINT"), null);
  withEnv("KEBAB_TTS_DEVICE", undefined, () => {
    const hint = polishChildCrashHint("SIGSEGV");
    assert.match(hint ?? "", /Node 22 LTS/);
    assert.match(hint ?? "", /WASM/);
    assert.doesNotMatch(hint ?? "", /This run set KEBAB_TTS_DEVICE=cpu/);
  });
  withEnv("KEBAB_TTS_DEVICE", "cpu", () => {
    const hint = polishChildCrashHint("SIGABRT");
    assert.match(hint ?? "", /This run set KEBAB_TTS_DEVICE=cpu/);
  });
});

function withEnv(name: string, value: string | undefined, run: () => void): void {
  const previous = process.env[name];
  if (value === undefined) {
    delete process.env[name];
  } else {
    process.env[name] = value;
  }
  try {
    run();
  } finally {
    if (previous === undefined) {
      delete process.env[name];
    } else {
      process.env[name] = previous;
    }
  }
}
