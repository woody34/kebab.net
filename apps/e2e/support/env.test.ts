import { test } from "node:test";
import assert from "node:assert/strict";
import {
  accountsFromTokens,
  isUnsupportedTtsDeviceError,
  polishChildCrashHint,
  ttsDevice,
} from "./env.ts";

test("accountsFromTokens reads email and password from the static map", () => {
  const accounts = accountsFromTokens(
    '{"dev-reader":{"uid":"u1","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","email":"ada@kebab.local","password":"admin","roles":["Admin"]}}',
  );
  assert.equal(accounts.reader.email, "rhea@kebab.local");
  assert.equal(accounts.reader.password, "reader");
  assert.equal(accounts.reader.role, "Reader");
  assert.equal(accounts.reader.name, "Rhea");
  assert.equal(accounts.reviewer.email, "rae@kebab.local");
  assert.equal(accounts.reviewer.password, "reviewer");
});

test("accountsFromTokens falls back to the token name when password is omitted", () => {
  const accounts = accountsFromTokens(
    '{"dev-reader":{"uid":"u1","email":"rhea@kebab.local","roles":["Reader"]},"dev-reviewer":{"uid":"u2","email":"rae@kebab.local","roles":["Reviewer"]},"dev-admin":{"uid":"u3","email":"ada@kebab.local","roles":["Admin"]}}',
  );
  assert.equal(accounts.reader.password, "dev-reader");
  assert.equal(accounts.reviewer.password, "dev-reviewer");
});

test("accountsFromTokens uses bundled emails when the map only has token keys", () => {
  const accounts = accountsFromTokens(
    '{"dev-reader":{"uid":"u1","roles":["Reader"]},"dev-reviewer":{"uid":"u2","roles":["Reviewer"]},"dev-admin":{"uid":"u3","roles":["Admin"]}}',
  );
  assert.equal(accounts.reader.email, "rhea@kebab.local");
  assert.equal(accounts.reader.password, "reader");
  assert.equal(accounts.reader.name, "Rhea");
  assert.equal(accounts.reviewer.email, "rae@kebab.local");
  assert.equal(accounts.reviewer.password, "reviewer");
});

test("accountsFromTokens unwraps quoted dotenv JSON", () => {
  const accounts = accountsFromTokens(
    `'{"dev-reader":{"uid":"u1","email":"rhea@kebab.local","password":"reader","roles":["Reader"]},"dev-reviewer":{"uid":"u2","email":"rae@kebab.local","password":"reviewer","roles":["Reviewer"]},"dev-admin":{"uid":"u3","email":"ada@kebab.local","password":"admin","roles":["Admin"]}}'`,
  );
  assert.equal(accounts.reader.email, "rhea@kebab.local");
  assert.equal(accounts.reviewer.email, "rae@kebab.local");
});

test("accountsFromTokens uses the bundled map when JSON is invalid", () => {
  const accounts = accountsFromTokens("{not-json");
  assert.equal(accounts.reader.email, "rhea@kebab.local");
  assert.equal(accounts.reader.password, "reader");
  assert.equal(accounts.reviewer.email, "rae@kebab.local");
});

test("ttsDevice defaults to cpu because kokoro-js in Node rejects wasm", () => {
  withEnv("KEBAB_TTS_DEVICE", undefined, () => {
    assert.equal(ttsDevice(), "cpu");
  });
});

test("ttsDevice is wasm only when KEBAB_TTS_DEVICE=wasm", () => {
  withEnv("KEBAB_TTS_DEVICE", "cpu", () => {
    assert.equal(ttsDevice(), "cpu");
  });
  withEnv("KEBAB_TTS_DEVICE", "wasm", () => {
    assert.equal(ttsDevice(), "wasm");
  });
  withEnv("KEBAB_TTS_DEVICE", "webgpu", () => {
    assert.equal(ttsDevice(), "cpu");
  });
});

test("isUnsupportedTtsDeviceError matches Transformers.js device failures", () => {
  assert.equal(
    isUnsupportedTtsDeviceError(
      new Error('Unsupported device: "wasm". Should be one of: cpu.'),
    ),
    true,
  );
  assert.equal(
    isUnsupportedTtsDeviceError(
      new Error(
        'Failed to initialize Kokoro TTS (model: onnx-community/Kokoro-82M-v1.0-ONNX, dtype: q8). Original error: Unsupported device: "wasm". Should be one of: cpu.',
      ),
    ),
    true,
  );
  assert.equal(isUnsupportedTtsDeviceError(new Error("model download failed")), false);
});

test("polishChildCrashHint explains SIGSEGV from native Kokoro", () => {
  assert.equal(polishChildCrashHint(null), null);
  assert.equal(polishChildCrashHint("SIGINT"), null);
  const hint = polishChildCrashHint("SIGSEGV");
  assert.match(hint ?? "", /Node 22 LTS/);
  assert.match(hint ?? "", /onnxruntime-node/);
  assert.doesNotMatch(hint ?? "", /WASM/);
  assert.doesNotMatch(hint ?? "", /This run set KEBAB_TTS_DEVICE=cpu/);
  assert.match(hint ?? "", /two copies of @huggingface\/transformers/);
  assert.match(polishChildCrashHint("SIGABRT") ?? "", /overrides/);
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
