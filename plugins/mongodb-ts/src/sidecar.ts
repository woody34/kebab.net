import { connect } from "nats";
import { MongoClient } from "mongodb";
import { ensureIndexes, handle } from "./plugin.ts";

const natsUrl = process.env.NATS_URL ?? "nats://127.0.0.1:4222";
const mongoUrl = process.env.KEBAB_MONGO_URL ?? "mongodb://127.0.0.1:27017";
const database = process.env.KEBAB_MONGO_DATABASE ?? "kebab";

const client = new MongoClient(mongoUrl);
await client.connect();
const db = client.db(database);
await ensureIndexes(db);

const nc = await connect({ servers: natsUrl, name: "kebab-data" });
const sub = nc.subscribe("kebab.data.>", { queue: "kebab-data" });
console.log(`kebab data sidecar listening on kebab.data.> via ${natsUrl}`);

for await (const msg of sub) {
  try {
    const reply = await handle(db, msg.subject, msg.data);
    if (msg.reply) {
      msg.respond(reply);
    }
  } catch (error) {
    console.error("data sidecar failed", msg.subject, error);
  }
}
