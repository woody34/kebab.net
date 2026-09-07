#!/usr/bin/env node
/**
 * Seeds a running kebab API with captured how-tos: the ingest zips produced by
 * `moon run docs-capture`, or any directory of packages shaped the same way
 * (steps.json plus its screenshots, mp4, and vtt).
 *
 * `tools/seed.mjs` covers the JSON fixtures that keep the listing and queue
 * from being empty. This one loads the real thing, with media, which is what
 * you want for a demo instance or a benchmark.
 *
 *   node tools/seed-captures.mjs
 *   node tools/seed-captures.mjs --api http://localhost:8080
 *   node tools/seed-captures.mjs --mode review ~/captures
 *   node tools/seed-captures.mjs ~/Downloads/clio-docs-output.zip
 *
 * A CI artifact is usually a bundle: one zip holding a package per article,
 * often twice (a raw capture and an enhanced one carrying the narrated mp4).
 * Bundles are expanded, one inner package at a time so a 1 GB artifact never
 * has to be held in memory, and a slug packaged more than once is sent once,
 * preferring the copy with the polished video.
 *
 * Modes:
 *   publish  ingest, approve, publish, mark verified            (default)
 *   review   ingest only, so every package waits in the queue
 *   revise   ingest an edited copy so each published article gains a
 *            proposed next version; ingest fingerprints the rendered body,
 *            so an unedited re-ingest settles as no-change and raises nothing
 *
 * Talking to a Production instance: bearer identities like `dev-reviewer` only
 * exist in Development, so the approve step is skipped automatically when it is
 * refused. The machine publish route carries its own admin override, which is
 * the whole path there.
 *
 * Tokens follow the API: a non-empty environment variable wins, then .env,
 * then .env.example, then the built-in development defaults. Those defaults are
 * only accepted against this machine; a deployment needs its own, and a remote
 * target also needs --yes:
 *
 *   KEBAB_INGEST_TOKEN=... KEBAB_PUBLISH_TOKEN=... \
 *     node tools/seed-captures.mjs --api https://docs.example.com --yes bundle.zip
 */
import { crc32, deflateRawSync, inflateRawSync } from "node:zlib";
import {
  closeSync,
  existsSync,
  openSync,
  readFileSync,
  readSync,
  readdirSync,
  statSync,
} from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const kebabRoot = join(dirname(fileURLToPath(import.meta.url)), "..");
const exampleEnv = loadDotEnvFile(join(kebabRoot, ".env.example"));
const localEnv = loadDotEnvFile(join(kebabRoot, ".env"));

/** Built-in values, only ever right for a local development API. */
const DEV_DEFAULTS = {
  KEBAB_API_URL: "http://127.0.0.1:3000",
  KEBAB_INGEST_TOKEN: "dev-ingest-token",
  KEBAB_PUBLISH_TOKEN: "dev-publish-token",
  KEBAB_REVIEWER_TOKEN: "dev-reviewer",
};

const options = parseArgs(process.argv.slice(2));
const API = (
  options.api ?? setting("KEBAB_API_URL", DEV_DEFAULTS.KEBAB_API_URL)
).replace(/\/$/, "");
const INGEST = setting("KEBAB_INGEST_TOKEN", DEV_DEFAULTS.KEBAB_INGEST_TOKEN);
const PUBLISH = setting(
  "KEBAB_PUBLISH_TOKEN",
  DEV_DEFAULTS.KEBAB_PUBLISH_TOKEN,
);
const REVIEWER = setting(
  "KEBAB_REVIEWER_TOKEN",
  DEV_DEFAULTS.KEBAB_REVIEWER_TOKEN,
);

const REVISION_NOTE =
  "Draft revision raised by tools/seed-captures.mjs; the captured steps are unchanged.";

/** Set once the API refuses a reviewer bearer, so we stop trying. */
let approvalUnavailable = false;

async function main() {
  guardRemoteTarget();
  if (!options.dryRun) {
    // A dry run only reads local files, so it should work without the target up.
    await requireApi();
  }
  const sources = collectSources(options.paths);
  if (sources.length === 0) {
    fail(`No .zip packages found under ${options.paths.join(", ")}`);
  }

  console.log(`${options.mode} ${sources.length} package(s) into ${API}`);
  if (options.dryRun) {
    for (const source of sources) console.log(`  would send ${source.label}`);
    return;
  }

  const started = Date.now();
  const results = [];
  const queue = [...sources];
  const workers = Array.from(
    { length: Math.min(options.concurrency, queue.length) },
    async () => {
      for (
        let source = queue.shift();
        source !== undefined;
        source = queue.shift()
      ) {
        const result = await seedOne(source);
        results.push(result);
        report(results.length, sources.length, result);
      }
    },
  );
  await Promise.all(workers);

  const counts = new Map();
  for (const { state } of results)
    counts.set(state, (counts.get(state) ?? 0) + 1);
  console.log([...counts].map(([state, n]) => `${state}: ${n}`).join(", "));

  const failures = results.filter((result) => result.state.endsWith("failed"));
  for (const failure of failures)
    console.error(`  ${failure.slug}: ${failure.detail}`);

  const seconds = (Date.now() - started) / 1000;
  console.log(`done in ${seconds.toFixed(1)}s`);
  if (failures.length > 0) process.exitCode = 1;
}

async function seedOne(source) {
  const slug = source.slug;
  let payload;
  try {
    payload = rewritePackage(
      source.load(),
      options.mode === "revise",
      options.keepRaw,
    );
  } catch (error) {
    return { slug, state: "package-failed", detail: message(error) };
  }

  if (payload.length > options.maxBytes) {
    return {
      slug,
      state: "package-failed",
      detail:
        `${mib(payload.length)} exceeds the ingest cap of ${mib(options.maxBytes)}. ` +
        `One package is one article; point this at the bundle or directory instead of a merged zip.`,
    };
  }

  const ingested = await send(
    "/api/ingest",
    payload,
    INGEST,
    "application/zip",
  );
  if (!ingested.ok) {
    return { slug, state: "ingest-failed", detail: detailOf(ingested) };
  }

  const outcome = ingested.json;
  const settled = outcome.noChange || outcome.deduped;
  if (options.mode !== "publish") {
    if (settled) {
      // The store already holds this exact body, so no revision was raised.
      return { slug, state: "already ingested", detail: "" };
    }
    return {
      slug,
      state: options.mode === "revise" ? "proposed" : "in-review",
      detail: "",
    };
  }

  // Even a settled ingest gets driven live: the matching revision may be one
  // an earlier `--mode review` run parked in the queue, and returning here
  // would leave it there while reporting success.
  const approved = await approve(outcome);
  if (approved !== null) {
    return { slug, state: "approve-failed", detail: approved };
  }

  const published = await send(
    "/api/publish",
    { articleId: outcome.articleId, revisionId: outcome.revisionId },
    PUBLISH,
  );
  if (!published.ok) {
    if (isAlreadyPublished(published)) {
      return { slug, state: "already published", detail: "" };
    }
    return { slug, state: "publish-failed", detail: detailOf(published) };
  }

  await send(
    "/api/verification",
    {
      runId: outcome.sourceRunId ?? `seed-captures-${slug}`,
      results: [{ slug, outcome: "passed" }],
    },
    INGEST,
  );
  return {
    slug,
    state: settled ? "published from queue" : "published",
    detail: "",
  };
}

/**
 * Publishing writes to whatever it is pointed at, and the default tokens are
 * public knowledge, so a run against anything that is not this machine has to
 * be deliberate: real tokens, and --yes to say the target is the intended one.
 */
function guardRemoteTarget() {
  let host;
  try {
    host = new URL(API).hostname;
  } catch {
    fail(`--api is not a URL: ${API}`);
  }
  const local = ["localhost", "127.0.0.1", "::1", "0.0.0.0", "[::1]"].includes(
    host,
  );
  if (local) {
    return;
  }

  const borrowed = [
    ["KEBAB_INGEST_TOKEN", INGEST],
    ["KEBAB_PUBLISH_TOKEN", PUBLISH],
  ].filter(([name, value]) => value === DEV_DEFAULTS[name]);
  if (borrowed.length > 0) {
    fail(
      `Refusing to talk to ${host} with the built-in development ${plural(borrowed.length, "token")}: ` +
        `${borrowed.map(([name]) => name).join(" and ")}. Export the deployment's own value(s) first.`,
    );
  }
  if (!options.yes) {
    fail(
      `${API} is not this machine, and ${options.mode} writes to it. ` +
        `Re-run with --yes once the target is right, or --dry-run to see what would be sent.`,
    );
  }
  console.log(`target ${API} (remote, confirmed with --yes)`);
}

function plural(n, word) {
  return n === 1 ? word : `${word}s`;
}

/** The workflow refuses Published -> Published, which is the happy path here. */
function isAlreadyPublished(response) {
  return (
    response.status === 409 &&
    /from Published to Published/i.test(String(response.json.error ?? ""))
  );
}

/** Returns null when the revision is approved or approval is not needed. */
async function approve(outcome) {
  if (approvalUnavailable) {
    return null;
  }
  const response = await send(
    `/api/articles/${outcome.articleId}/approve`,
    { revisionId: outcome.revisionId },
    REVIEWER,
  );
  if (response.ok) {
    return null;
  }
  if (response.status === 401 || response.status === 403) {
    // Production has no bearer reviewer; the publish token overrides the gate.
    approvalUnavailable = true;
    console.log(
      "  reviewer bearer refused; publishing with the machine token override",
    );
    return null;
  }
  if (response.status === 409) {
    // Already approved, or already live; let the publish call say which.
    return null;
  }
  return detailOf(response);
}

/**
 * Rebuilds the package: drops the raw WebM source unless asked to keep it (the
 * API serves the polished mp4, and the raw file doubles the upload), and for
 * revise mode edits steps.json so the body differs from what is published.
 */
function rewritePackage(zip, revise, keepRaw) {
  const source = bufferSource(zip);
  const entries = listEntries(source)
    .filter((entry) => keepRaw || !entry.name.endsWith(".webm"))
    .map((entry) => {
      const data = readEntry(source, entry);
      if (!revise || basename(entry.name) !== "steps.json") {
        return { name: entry.name, data };
      }
      const manifest = JSON.parse(data.toString("utf8"));
      manifest.overview = `${String(manifest.overview ?? "").trimEnd()} ${REVISION_NOTE}`;
      return {
        name: entry.name,
        data: Buffer.from(`${JSON.stringify(manifest, null, 2)}\n`, "utf8"),
      };
    });
  if (!entries.some((entry) => basename(entry.name) === "steps.json")) {
    throw new Error("no steps.json; this is not an ingest package");
  }
  return zipStore(entries);
}

async function send(path, body, token, contentType = "application/json") {
  const isBuffer = Buffer.isBuffer(body);
  const response = await fetch(`${API}${path}`, {
    method: "POST",
    headers: {
      Authorization: `Bearer ${token}`,
      ...(body === undefined ? {} : { "Content-Type": contentType }),
    },
    body:
      body === undefined ? undefined : isBuffer ? body : JSON.stringify(body),
  });
  const text = await response.text();
  let json = {};
  if (text) {
    try {
      json = JSON.parse(text);
    } catch {
      json = { error: text.slice(0, 200) };
    }
  }
  return { ok: response.ok, status: response.status, json };
}

function detailOf(response) {
  return `HTTP ${response.status} ${String(response.json.error ?? "").slice(0, 160)}`.trim();
}

async function requireApi() {
  try {
    const response = await fetch(`${API}/api/health`);
    if (!response.ok) {
      fail(`kebab API at ${API} answered ${response.status}`);
    }
  } catch (error) {
    fail(`kebab API not reachable at ${API} (${message(error)})`);
  }
}

// ---------- sources ----------

/**
 * Turns the given paths into one loadable package per article. A zip whose own
 * entries are zips is a bundle and gets expanded; anything else is taken as a
 * single package.
 */
function collectSources(paths) {
  const zips = [];
  for (const entry of paths) {
    if (!existsSync(entry)) {
      fail(`No such path: ${entry}`);
    }
    if (statSync(entry).isFile()) {
      zips.push(entry);
    } else {
      walk(entry, zips);
    }
  }

  const sources = [];
  for (const path of [...new Set(zips)].sort()) {
    sources.push(...sourcesFrom(path));
  }
  return dedupeBySlug(sources);
}

function sourcesFrom(path) {
  const source = fileSource(path);
  try {
    const inner = listEntries(source).filter((entry) =>
      entry.name.endsWith(".zip"),
    );
    if (inner.length === 0) {
      return [
        {
          slug: basenameWithoutZip(path),
          label: path,
          hasVideo: undefined,
          load: () => readFileSync(path),
        },
      ];
    }
    console.log(
      `  ${basename(path)} is a bundle of ${inner.length} package(s)`,
    );
    return inner.map((entry) => ({
      slug: basenameWithoutZip(entry.name),
      label: `${basename(path)}:${entry.name}`,
      // The enhanced copy of a capture is the one carrying the narrated mp4.
      hasVideo: /publish|enhanced/i.test(entry.name),
      load: () => {
        const handle = fileSource(path);
        try {
          return readEntry(handle, entry);
        } finally {
          handle.close();
        }
      },
    }));
  } finally {
    source.close();
  }
}

/** A slug packaged twice (raw capture and enhanced) is sent once. */
function dedupeBySlug(sources) {
  const bySlug = new Map();
  for (const source of sources) {
    const seen = bySlug.get(source.slug);
    if (!seen || (source.hasVideo && !seen.hasVideo)) {
      bySlug.set(source.slug, source);
    }
  }
  const dropped = sources.length - bySlug.size;
  if (dropped > 0) {
    console.log(`  ${dropped} duplicate slug(s) skipped`);
  }
  return [...bySlug.values()].sort((a, b) => a.slug.localeCompare(b.slug));
}

function walk(dir, found) {
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    const stats = statSync(path);
    if (stats.isDirectory()) {
      walk(path, found);
    } else if (name.endsWith(".zip")) {
      found.push(path);
    }
  }
}

function report(done, total, result) {
  const noisy = result.state.endsWith("failed");
  if (noisy || done % 25 === 0 || done === total) {
    console.log(
      `  ${done}/${total} ${result.slug} ${result.state} ${result.detail}`.trimEnd(),
    );
  }
}

// ---------- zip ----------
//
// Read through the central directory over an accessor, so a bundle can be
// opened from disk and one inner package pulled out at a time rather than
// inflating a multi-gigabyte artifact into memory.

function fileSource(path) {
  const fd = openSync(path, "r");
  return {
    size: statSync(path).size,
    read(offset, length) {
      const buffer = Buffer.alloc(length);
      let read = 0;
      while (read < length) {
        const n = readSync(fd, buffer, read, length - read, offset + read);
        if (n <= 0) break;
        read += n;
      }
      return buffer;
    },
    close() {
      closeSync(fd);
    },
  };
}

function bufferSource(buffer) {
  return {
    size: buffer.length,
    read: (offset, length) => buffer.subarray(offset, offset + length),
    close() {},
  };
}

function listEntries(source) {
  const tailLength = Math.min(source.size, 66_000);
  const tail = source.read(source.size - tailLength, tailLength);
  let eocd = -1;
  for (let i = tail.length - 22; i >= 0; i--) {
    if (tail.readUInt32LE(i) === 0x06054b50) {
      eocd = i;
      break;
    }
  }
  if (eocd === -1) {
    throw new Error("corrupt zip: no end-of-central-directory record");
  }

  const count = tail.readUInt16LE(eocd + 10);
  const directorySize = tail.readUInt32LE(eocd + 12);
  const directoryOffset = tail.readUInt32LE(eocd + 16);
  const directory = source.read(directoryOffset, directorySize);

  const entries = [];
  let offset = 0;
  for (let i = 0; i < count; i++) {
    if (directory.readUInt32LE(offset) !== 0x02014b50) {
      throw new Error("corrupt zip: bad central directory signature");
    }
    const method = directory.readUInt16LE(offset + 10);
    const compressedSize = directory.readUInt32LE(offset + 20);
    const size = directory.readUInt32LE(offset + 24);
    const nameLength = directory.readUInt16LE(offset + 28);
    const extraLength = directory.readUInt16LE(offset + 30);
    const commentLength = directory.readUInt16LE(offset + 32);
    const localOffset = directory.readUInt32LE(offset + 42);
    const name = directory.toString(
      "utf8",
      offset + 46,
      offset + 46 + nameLength,
    );
    if (!name.endsWith("/")) {
      entries.push({ name, method, compressedSize, size, localOffset });
    }
    offset += 46 + nameLength + extraLength + commentLength;
  }
  return entries;
}

function readEntry(source, entry) {
  const header = source.read(entry.localOffset, 30);
  const nameLength = header.readUInt16LE(26);
  const extraLength = header.readUInt16LE(28);
  const start = entry.localOffset + 30 + nameLength + extraLength;
  const raw = source.read(start, entry.compressedSize);
  return entry.method === 0 ? Buffer.from(raw) : inflateRawSync(raw);
}

/** Deflated zip, entries keyed by basename the way kebab's ingest expects. */
function zipStore(entries) {
  const locals = [];
  const centrals = [];
  let offset = 0;

  for (const entry of entries) {
    const name = Buffer.from(basename(entry.name), "utf8");
    const crc = crc32(entry.data) >>> 0;
    const deflated = deflateRawSync(entry.data);
    const useDeflate = deflated.length < entry.data.length;
    const data = useDeflate ? deflated : entry.data;
    const method = useDeflate ? 8 : 0;

    const local = Buffer.alloc(30 + name.length);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(method, 8);
    local.writeUInt32LE(crc, 14);
    local.writeUInt32LE(data.length, 18);
    local.writeUInt32LE(entry.data.length, 22);
    local.writeUInt16LE(name.length, 26);
    name.copy(local, 30);
    locals.push(local, data);

    const central = Buffer.alloc(46 + name.length);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(method, 10);
    central.writeUInt32LE(crc, 16);
    central.writeUInt32LE(data.length, 20);
    central.writeUInt32LE(entry.data.length, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt32LE(offset, 42);
    name.copy(central, 46);
    centrals.push(central);
    offset += local.length + data.length;
  }

  const centralDir = Buffer.concat(centrals);
  const eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0);
  eocd.writeUInt16LE(entries.length, 8);
  eocd.writeUInt16LE(entries.length, 10);
  eocd.writeUInt32LE(centralDir.length, 12);
  eocd.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, centralDir, eocd]);
}

// ---------- plumbing ----------

function parseArgs(argv) {
  const parsed = {
    api: undefined,
    mode: "publish",
    concurrency: 4,
    keepRaw: false,
    yes: false,
    dryRun: false,
    // Matches IngestLimits.MaxRequestBytes so an oversized package is named
    // here rather than coming back as a 413.
    maxBytes: 100 * 1024 * 1024,
    paths: [],
  };
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i];
    if (arg === "--help" || arg === "-h") {
      usage();
      process.exit(0);
    } else if (arg === "--api") {
      parsed.api = argv[++i];
    } else if (arg === "--mode") {
      parsed.mode = argv[++i];
    } else if (arg === "--concurrency") {
      parsed.concurrency = Number(argv[++i]);
    } else if (arg === "--max-bytes") {
      parsed.maxBytes = Number(argv[++i]);
    } else if (arg === "--keep-raw") {
      parsed.keepRaw = true;
    } else if (arg === "--yes") {
      parsed.yes = true;
    } else if (arg === "--dry-run") {
      parsed.dryRun = true;
    } else if (arg.startsWith("-")) {
      fail(`Unknown option ${arg}`);
    } else {
      parsed.paths.push(arg);
    }
  }
  if (!["publish", "review", "revise"].includes(parsed.mode)) {
    fail(`--mode must be publish, review, or revise (got ${parsed.mode})`);
  }
  if (!Number.isInteger(parsed.concurrency) || parsed.concurrency < 1) {
    fail("--concurrency must be a positive integer");
  }
  if (!Number.isFinite(parsed.maxBytes) || parsed.maxBytes < 1) {
    fail("--max-bytes must be a positive number");
  }
  if (parsed.paths.length === 0) {
    parsed.paths = [join(kebabRoot, "apps", "e2e", "output")];
  }
  return parsed;
}

function usage() {
  console.log(`Usage: node tools/seed-captures.mjs [options] [path...]

  --api URL          kebab API (default KEBAB_API_URL, then http://127.0.0.1:3000)
  --mode MODE        publish (default), review, or revise
  --concurrency N    parallel packages (default 4)
  --max-bytes N      per-package ceiling (default 104857600, the ingest cap)
  --keep-raw         keep *.raw.webm instead of stripping it
  --yes              confirm a target that is not this machine
  --dry-run          list what would be sent
  -h, --help         this text

Paths may be directories, single packages, or a bundle zip holding one package
per article. Directories are searched recursively. Defaults to apps/e2e/output.`);
}

function basename(name) {
  const normalised = name.replace(/\\/g, "/");
  return normalised.slice(normalised.lastIndexOf("/") + 1);
}

function basenameWithoutZip(path) {
  return basename(path).replace(/\.zip$/, "");
}

function mib(bytes) {
  return `${(bytes / 1024 / 1024).toFixed(1)} MiB`;
}

function message(error) {
  return error instanceof Error ? error.message : String(error);
}

function fail(text) {
  console.error(text);
  process.exit(1);
}

function setting(name, fallback) {
  const fromEnv = process.env[name];
  if (fromEnv) return fromEnv;
  return localEnv[name] || exampleEnv[name] || fallback;
}

function loadDotEnvFile(path) {
  if (!existsSync(path)) return {};
  const values = {};
  for (const line of readFileSync(path, "utf8").split(/\r?\n/)) {
    const trimmed = line.trim();
    if (!trimmed || trimmed.startsWith("#")) continue;
    const eq = trimmed.indexOf("=");
    if (eq === -1) continue;
    values[trimmed.slice(0, eq).trim()] = trimmed
      .slice(eq + 1)
      .trim()
      .replace(/^['"]/, "")
      .replace(/['"]$/, "");
  }
  return values;
}

await main();
