import assert from "node:assert/strict";
import { test } from "node:test";
import { parseDotEnv } from "./load-env.mjs";

test("parseDotEnv strips quotes and skips comments", () => {
  const values = parseDotEnv(
    [
      "# comment",
      "KEBAB_INGEST_TOKEN=dev-ingest-token",
      "KEBAB_DEV_TOKENS='{\"dev-reader\":{\"roles\":[\"Reader\"]}}'",
      "",
    ].join("\n"),
  );
  assert.equal(values.KEBAB_INGEST_TOKEN, "dev-ingest-token");
  assert.equal(values.KEBAB_DEV_TOKENS, '{"dev-reader":{"roles":["Reader"]}}');
});
