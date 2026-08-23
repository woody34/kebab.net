import { test } from "node:test";
import assert from "node:assert/strict";
import { apiUnreachableMessage } from "./api.ts";

test("apiUnreachableMessage tells the operator to keep the API up through polish", () => {
  assert.match(
    apiUnreachableMessage("http://127.0.0.1:3000", "fetch failed"),
    /holds the API through polish/,
  );
});
