import { connect } from "nats";
import { createApp, createAuth, migrateAndSeed } from "./server.mjs";
import { openStore } from "./store.mjs";
import { handleAuth } from "./bus.mjs";

const { database, kind, migrate } = await openStore();
console.log(`kebab auth sidecar using the ${kind} store`);

const seed = JSON.parse(process.env.BETTER_AUTH_SEED ?? "[]");
const auth = createAuth(database);
await migrateAndSeed(auth, seed, { migrate });

if (process.env.NATS_URL) {
  const nc = await connect({ servers: process.env.NATS_URL, name: "kebab-auth" });
  const sub = nc.subscribe("kebab.auth.>", { queue: "kebab-auth" });
  (async () => {
    for await (const msg of sub) {
      try {
        const reply = await handleAuth(auth, msg.subject, msg.data);
        if (msg.reply) {
          msg.respond(Buffer.from(JSON.stringify(reply), "utf8"));
        }
      } catch (error) {
        console.error("auth sidecar failed", msg.subject, error);
      }
    }
  })();
  console.log(`kebab auth sidecar listening on kebab.auth.> via ${process.env.NATS_URL}`);
}

const port = Number(process.env.PORT ?? 3301);
createApp(auth).listen(port, "0.0.0.0", () => {
  console.log(`kebab better-auth listening on ${port}`);
});
