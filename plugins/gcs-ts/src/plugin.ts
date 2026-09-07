import { Storage, type Bucket } from "@google-cloud/storage";

export type GcsObjectStoreOptions = {
  projectId: string;
  bucket: string;
  /** Emulator origin, e.g. http://gcs:4443. Omit for real Cloud Storage. */
  apiEndpoint?: string;
};

export class GcsObjectStore {
  private readonly bucket: Bucket;

  constructor(options: GcsObjectStoreOptions) {
    // The client reads STORAGE_EMULATOR_HOST once, here, and takes it as its
    // entire base URL -- so the JSON API loses its /storage/v1 prefix and every
    // read 404s while uploads keep working on their separate upload path. That
    // asymmetry reads as "the upload is broken" when the bytes are really in
    // the bucket. apiEndpoint is the option that behaves, so hide the variable
    // for the length of construction. Restored immediately; nothing else sees it.
    const legacy = process.env.STORAGE_EMULATOR_HOST;
    delete process.env.STORAGE_EMULATOR_HOST;
    try {
      this.bucket = this.build(options);
    } finally {
      if (legacy !== undefined) {
        process.env.STORAGE_EMULATOR_HOST = legacy;
      }
    }
  }

  private build(options: GcsObjectStoreOptions): Bucket {
    const storage = new Storage({
      projectId: options.projectId,
      ...(options.apiEndpoint ? { apiEndpoint: options.apiEndpoint } : {}),
    });
    return storage.bucket(options.bucket);
  }

  async put(key: string, bytes: Buffer): Promise<void> {
    await this.bucket.file(key).save(bytes, { resumable: false });
  }

  async get(key: string): Promise<Buffer | null> {
    const file = this.bucket.file(key);
    const [exists] = await file.exists();
    if (!exists) {
      return null;
    }

    const [bytes] = await file.download();
    return bytes;
  }
}

export async function ensureBucket(apiEndpoint: string, projectId: string, bucket: string): Promise<void> {
  const response = await fetch(`${apiEndpoint}/storage/v1/b?project=${encodeURIComponent(projectId)}`, {
    method: "POST",
    headers: { "content-type": "application/json" },
    body: JSON.stringify({ name: bucket }),
  });
  if (!response.ok && response.status !== 409) {
    throw new Error(`fake-gcs-server failed to create bucket: ${response.status} ${await response.text()}`);
  }
}
