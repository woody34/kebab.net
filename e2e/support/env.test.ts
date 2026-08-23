import { test } from "node:test";
import assert from "node:assert/strict";
import { accountsFromTokens } from "./env.ts";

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
