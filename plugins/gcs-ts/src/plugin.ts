import { Storage, type Bucket } from "@google-cloud/storage";

export type GcsObjectStoreOptions = {
  projectId: string;
  bucket: string;
  apiEndpoint: string;
};

export class GcsObjectStore {
  private readonly bucket: Bucket;

  constructor(options: GcsObjectStoreOptions) {
    const storage = new Storage({
      projectId: options.projectId,
      apiEndpoint: options.apiEndpoint,
    });
    this.bucket = storage.bucket(options.bucket);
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
