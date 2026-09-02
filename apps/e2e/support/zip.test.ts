import { test } from "node:test";
import assert from "node:assert/strict";
import { zipStore } from "./zip.ts";

test("zipStore writes a PK zip that python can open", async () => {
  const { execFileSync } = await import("node:child_process");
  const { mkdtempSync, writeFileSync } = await import("node:fs");
  const { tmpdir } = await import("node:os");
  const { join } = await import("node:path");
  const dir = mkdtempSync(join(tmpdir(), "kebab-zip-"));
  const zipPath = join(dir, "out.zip");
  writeFileSync(
    zipPath,
    zipStore([
      { name: "steps.json", data: Buffer.from('{"ok":true}', "utf8") },
      { name: "01.png", data: Buffer.from([137, 80, 78, 71]) },
    ]),
  );
  const listing = execFileSync("python3", ["-c", `import zipfile; z=zipfile.ZipFile(${JSON.stringify(zipPath)}); print(','.join(z.namelist()))`], {
    encoding: "utf8",
  });
  assert.equal(listing.trim(), "steps.json,01.png");
  const inner = execFileSync("python3", ["-c", `import zipfile; z=zipfile.ZipFile(${JSON.stringify(zipPath)}); print(z.read('steps.json').decode())`], {
    encoding: "utf8",
  });
  assert.equal(inner.trim(), '{"ok":true}');
});
