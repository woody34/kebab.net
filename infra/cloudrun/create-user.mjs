#!/usr/bin/env node
// Create or update one kebab account in a deployed MongoDB.
//
// It runs the same createAuth + seedUsers path the sidecar uses at startup, so
// the password hashing, the schema and the role field are whatever better-auth
// says they are today. Writing user documents into Mongo by hand would mean
// reimplementing scrypt salting and guessing at a schema that is not ours.
//
// Input comes from the environment, never from a prompt. Reading a hidden
// password in Node means either a second reader on a stdin that readline
// already owns, or a fake output stream that breaks readline's terminal
// handling; both hang. The shell has `read -rs` and gets this right, so
// infra/cloudrun/create-user.sh does the asking and this does the writing.
// That also leaves this script scriptable and testable without a terminal.
//
// Nothing is deployed and no Cloud Run config changes: it connects straight to
// the database and exits.
import { openStore } from "../../apps/sidecar-better-auth/src/store.mjs";
import { createAuth, migrateAndSeed } from "../../apps/sidecar-better-auth/src/server.mjs";

const ROLES = ["Reader", "Reviewer", "Admin", "Root"];

// Blank is unset: the wrapper exports every variable, empty when not supplied,
// and ?? only falls through on null.
const setting = (name) => {
  const value = process.env[name]?.trim();
  return value ? value : undefined;
};

const fail = (message) => {
  console.error(message);
  process.exit(1);
};

const email = setting("KEBAB_USER_EMAIL");
if (!email) fail("KEBAB_USER_EMAIL is required");
if (!email.includes("@")) fail(`"${email}" is not an email address`);

const name = setting("KEBAB_USER_NAME") ?? email.split("@")[0];

const role = setting("KEBAB_USER_ROLE") ?? "Root";
if (!ROLES.includes(role)) fail(`role must be one of ${ROLES.join(", ")}, got "${role}"`);

const password = setting("KEBAB_USER_PASSWORD");
if (!password) fail("KEBAB_USER_PASSWORD is required");
// better-auth's own floor is 4 because the demo fixtures use short words like
// "root". That is a local-fixture decision and has no business governing an
// account on a deployed service.
if (password.length < 12) fail("use at least 12 characters for a deployed account");

const store = await openStore();
console.log(`store: ${store.kind}`);
try {
  const auth = createAuth(store.database);
  const context = await auth.$context;
  const existing = await context.internalAdapter.findUserByEmail(email);

  await migrateAndSeed(auth, [{ email, password, name, role }], { migrate: store.migrate });

  // seedUsers only updates name and role for an account that already exists; it
  // deliberately does not touch the password. Report which happened rather than
  // let someone believe they just reset a forgotten one.
  if (existing?.user) {
    console.log(`updated ${email}: name "${name}", role ${role}`);
    console.log("the existing password was left unchanged");
  } else {
    console.log(`created ${email} as ${role}`);
  }
} finally {
  await store.close();
}
