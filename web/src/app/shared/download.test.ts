import assert from "node:assert/strict";
import { test } from "node:test";
import { sanitizeDownloadName } from "./download.ts";

test("sanitizeDownloadName strips path and reserved characters", () => {
  assert.equal(sanitizeDownloadName("../../etc/passwd"), "passwd");
  assert.equal(sanitizeDownloadName("report:final*.csv"), "report-final-.csv");
  assert.equal(sanitizeDownloadName("...hidden"), "hidden");
  assert.equal(sanitizeDownloadName("   "), "download");
});
