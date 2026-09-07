#!/usr/bin/env node
/**
 * Writes Brotli and gzip siblings for every text asset in a build output, so
 * the API can serve `main-EB4JZVSS.js.br` when a browser accepts it and never
 * spends CPU compressing the same immutable file again.
 *
 * Compressing here rather than at request time is what buys the ratio: this
 * runs Brotli at quality 11, which is far too slow to do per response, and the
 * output is written once per build instead of once per visitor.
 *
 *   node tools/precompress.mjs dist/kebab-web/browser
 */
import { readdirSync, readFileSync, statSync, writeFileSync } from "node:fs";
import { join, extname } from "node:path";
import { brotliCompressSync, constants, gzipSync } from "node:zlib";

/** Text formats a browser fetches directly. Source maps are for us, not readers. */
const COMPRESSIBLE = new Set([
  ".js",
  ".css",
  ".html",
  ".svg",
  ".json",
  ".txt",
  ".xml",
  ".webmanifest",
]);

/**
 * Below roughly a packet there is nothing to win, and a second file plus the
 * negotiation is not free.
 */
const MIN_BYTES = 1024;

const root = process.argv[2];
if (!root) {
  console.error("usage: precompress.mjs <directory>");
  process.exit(1);
}

function* walk(dir) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isDirectory()) yield* walk(path);
    else yield path;
  }
}

let files = 0;
let raw = 0;
let brotli = 0;

for (const path of walk(root)) {
  if (path.endsWith(".br") || path.endsWith(".gz")) continue;
  if (!COMPRESSIBLE.has(extname(path))) continue;
  if (statSync(path).size < MIN_BYTES) continue;

  const source = readFileSync(path);
  const br = brotliCompressSync(source, {
    params: {
      [constants.BROTLI_PARAM_QUALITY]: 11,
      [constants.BROTLI_PARAM_SIZE_HINT]: source.length,
    },
  });
  const gz = gzipSync(source, { level: 9 });

  // A file that does not shrink is left alone, so the middleware never has to
  // choose between two encodings that both cost more than the original.
  if (br.length < source.length) writeFileSync(`${path}.br`, br);
  if (gz.length < source.length) writeFileSync(`${path}.gz`, gz);

  files += 1;
  raw += source.length;
  brotli += Math.min(br.length, source.length);
}

const saved = raw - brotli;
console.log(
  `precompress: ${files} files, ${raw.toLocaleString()} -> ${brotli.toLocaleString()} bytes brotli` +
    (raw ? ` (-${Math.round((100 * saved) / raw)}%)` : ""),
);
