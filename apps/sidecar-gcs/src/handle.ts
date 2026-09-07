import { GcsObjectStore } from "./plugin.ts";

export type BusRequest = { requestId: string; payload: Record<string, unknown> };
export type BusReply = {
  requestId: string;
  ok: boolean;
  body: unknown;
  error: { code: string; message: string } | null;
};

const objectsPut = "kebab.objects.put";
const objectsGet = "kebab.objects.get";

const ok = (requestId: string, body: unknown): BusReply => ({
  requestId,
  ok: true,
  body,
  error: null,
});

const fail = (requestId: string, message: string): BusReply => ({
  requestId,
  ok: false,
  body: null,
  error: { code: "backend", message },
});

export async function handle(
  store: Pick<GcsObjectStore, "put" | "get">,
  subject: string,
  raw: Buffer | Uint8Array,
): Promise<Buffer> {
  const request = JSON.parse(Buffer.from(raw).toString("utf8")) as BusRequest;
  const id = request.requestId ?? "unknown";
  const payload = request.payload ?? {};
  try {
    switch (subject) {
      case objectsPut: {
        const key = String(payload.key ?? "");
        const bytes = Buffer.from(String(payload.bytes ?? ""), "base64");
        await store.put(key, bytes);
        return Buffer.from(JSON.stringify(ok(id, null)), "utf8");
      }
      case objectsGet: {
        const key = String(payload.key ?? "");
        const stored = await store.get(key);
        return Buffer.from(
          JSON.stringify(ok(id, { bytes: stored ? stored.toString("base64") : null })),
          "utf8",
        );
      }
      default:
        return Buffer.from(JSON.stringify(fail(id, `Unknown subject ${subject}`)), "utf8");
    }
  } catch (error) {
    const message = error instanceof Error ? error.message : String(error);
    return Buffer.from(JSON.stringify(fail(id, message)), "utf8");
  }
}
