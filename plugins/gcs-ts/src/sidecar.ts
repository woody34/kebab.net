import { connect } from "nats";
import { GcsObjectStore, ensureBucket } from "./plugin.ts";
import { handle } from "./handle.ts";

// Blank is unset. Deployments clear a variable by setting it empty rather than
// removing it, and ?? only falls through on null.
const setting = (name: string): string | undefined => {
  const value = process.env[name]?.trim();
  return value ? value : undefined;
};

const natsUrl = setting("NATS_URL") ?? "nats://127.0.0.1:4222";
const projectId = setting("KEBAB_GCS_PROJECT") ?? "kebab";
const bucket = setting("KEBAB_GCS_BUCKET") ?? "kebab";

// No endpoint means real Google Cloud Storage with the runtime credentials.
const endpoint = setting("KEBAB_GCS_ENDPOINT") ?? setting("STORAGE_EMULATOR_HOST");

// Emulators start empty and need the bucket made. A real bucket is created by
// deploy/cloudrun/bootstrap.sh, and the runtime account cannot create one.
if (endpoint) {
  for (let attempt = 1; ; attempt++) {
    try {
      await ensureBucket(endpoint, projectId, bucket);
      break;
    } catch (error) {
      if (attempt >= 30) {
        throw error;
      }
      console.error(`object sidecar waiting for GCS (attempt ${attempt})`, error);
      await new Promise((resolve) => setTimeout(resolve, 2000));
    }
  }
}
const store = new GcsObjectStore({ projectId, bucket, apiEndpoint: endpoint });
console.log(
  `kebab object sidecar using bucket ${bucket} via ${endpoint ?? "real Google Cloud Storage"}`,
);

const nc = await connect({ servers: natsUrl, name: "kebab-objects" });
const sub = nc.subscribe("kebab.objects.>", { queue: "kebab-objects" });
console.log(`kebab object sidecar listening on kebab.objects.> via ${natsUrl}`);

for await (const msg of sub) {
  try {
    const reply = await handle(store, msg.subject, msg.data);
    if (msg.reply) {
      msg.respond(reply);
    }
  } catch (error) {
    console.error("object sidecar failed", msg.subject, error);
  }
}
