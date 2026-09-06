/**
 * Small in-memory cache with a freshness window and in-flight de-duplication.
 * Framework-free so it can be unit tested under plain Node.
 *
 * - `peek` returns whatever is stored, fresh or stale, for instant paint.
 * - `get` returns a fresh entry, or awaits the single in-flight fetch for the
 *   key, or starts one. A stale entry is replaced rather than returned.
 * - `clear` drops every entry and forgets in-flight fetches, so a fetch that
 *   started before an invalidation cannot repopulate the cache afterwards.
 */
export interface CacheHit<T> {
  value: T;
  fresh: boolean;
}

interface Entry<T> {
  value: T;
  storedAt: number;
}

export class MemoryCache {
  private readonly entries = new Map<string, Entry<unknown>>();
  private readonly inflight = new Map<string, Promise<unknown>>();
  private generation = 0;
  private readonly ttlMs: number;
  private readonly now: () => number;

  constructor(ttlMs: number, now: () => number = () => Date.now()) {
    this.ttlMs = ttlMs;
    this.now = now;
  }

  peek<T>(key: string): CacheHit<T> | undefined {
    const entry = this.entries.get(key) as Entry<T> | undefined;
    if (!entry) {
      return undefined;
    }
    return { value: entry.value, fresh: this.isFresh(entry) };
  }

  async get<T>(key: string, fetcher: () => Promise<T>): Promise<T> {
    const entry = this.entries.get(key) as Entry<T> | undefined;
    if (entry && this.isFresh(entry)) {
      return entry.value;
    }
    const pending = this.inflight.get(key) as Promise<T> | undefined;
    if (pending) {
      return pending;
    }
    const generation = this.generation;
    const request = fetcher().then(
      (value) => {
        if (generation === this.generation) {
          this.entries.set(key, { value, storedAt: this.now() });
          this.inflight.delete(key);
        }
        return value;
      },
      (error: unknown) => {
        if (generation === this.generation) {
          this.inflight.delete(key);
        }
        throw error;
      },
    );
    this.inflight.set(key, request);
    return request;
  }

  set<T>(key: string, value: T): void {
    this.entries.set(key, { value, storedAt: this.now() });
  }

  has(key: string): boolean {
    return this.entries.has(key);
  }

  clear(): void {
    this.generation += 1;
    this.entries.clear();
    this.inflight.clear();
  }

  private isFresh(entry: Entry<unknown>): boolean {
    return this.now() - entry.storedAt < this.ttlMs;
  }
}
