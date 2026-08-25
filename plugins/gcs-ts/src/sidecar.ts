import { connect } from "nats";
import { GcsObjectStore, ensureBucket } from "./plugin.ts";
import { handle } from "./handle.ts";

const natsUrl = process.env.NATS_URL ?? "nats://127.0.0.1:4222";
const endpoint =
  process.env.KEBAB_GCS_ENDPOINT ?? process.env.STORAGE_EMULATOR_HOST ?? "http://127.0.0.1:4443";
const projectId = process.env.KEBAB_GCS_PROJECT ?? "kebab";
const bucket = process.env.KEBAB_GCS_BUCKET ?? "kebab";

process.env.STORAGE_EMULATOR_HOST ??= endpoint;
await ensureBucket(endpoint, projectId, bucket);
const store = new GcsObjectStore({ projectId, bucket, apiEndpoint: endpoint });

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
