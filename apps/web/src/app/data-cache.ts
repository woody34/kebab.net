import {
  Injectable,
  Signal,
  effect,
  inject,
  isDevMode,
  signal,
  untracked,
} from "@angular/core";
import { ApiService } from "./api";
import { SessionStore } from "./session";
import { CacheHit, MemoryCache } from "./shared/memory-cache";

/**
 * One cache per data model, so a mutation invalidates only what it can
 * change. Auth (`/api/auth/*`, `/api/me`) is deliberately not cached.
 *
 *   kb       published article list and bodies       review actions
 *   reader   bookmarks and subscriptions              save / follow toggles
 *   reviews  review queue and review detail           verdicts, assignees, publish
 *   admin    feedback and article requests            resolve / redact
 *   control  appearance overlay                       save appearance, logo
 *   inbox    notifications                            mark read
 *   profile  own profile                              save profile, photo
 */
export type CacheScopeName =
  "kb" | "reader" | "reviews" | "admin" | "control" | "inbox" | "profile";

const MINUTE = 60_000;

/** Freshness window per scope; our own mutations invalidate regardless. */
const TTL_MS: Record<CacheScopeName, number> = {
  kb: 5 * MINUTE,
  reader: 5 * MINUTE,
  reviews: MINUTE,
  admin: MINUTE,
  control: 5 * MINUTE,
  inbox: MINUTE,
  profile: 5 * MINUTE,
};

export class CacheScope {
  private readonly cache: MemoryCache;
  private readonly versionSignal = signal(0);

  /** Increments on every invalidation; stores watch it to reload. */
  readonly version: Signal<number> = this.versionSignal.asReadonly();

  constructor(
    ttlMs: number,
    private readonly fetch: <T>(path: string) => Promise<T>,
  ) {
    this.cache = new MemoryCache(ttlMs);
  }

  /** Cached body for the path, fresh or stale, or undefined. */
  peek<T>(path: string): CacheHit<T> | undefined {
    return this.cache.peek<T>(path);
  }

  /** Fresh body for the path, fetching (once) when missing or stale. */
  get<T>(path: string): Promise<T> {
    return this.cache.get<T>(path, () => this.fetch<T>(path));
  }

  /**
   * Stale-while-revalidate: apply whatever is cached immediately, then apply
   * a fresh copy if the cached one was missing or stale. Resolves to whether
   * anything was painted from cache before the network was consulted.
   */
  async load<T>(path: string, apply: (value: T) => void): Promise<boolean> {
    const hit = this.peek<T>(path);
    if (hit) {
      apply(hit.value);
      if (hit.fresh) {
        return true;
      }
    }
    apply(await this.get<T>(path));
    return hit !== undefined;
  }

  /** Seed the cache with a body the server just returned from a write. */
  put<T>(path: string, value: T): void {
    this.cache.set(path, value);
  }

  invalidate(): void {
    this.cache.clear();
    this.versionSignal.update((n) => n + 1);
  }
}

@Injectable({ providedIn: "root" })
export class DataCache {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly scopes = new Map<CacheScopeName, CacheScope>();
  private owner: string | null = null;

  constructor() {
    // Dev console handle: `kbCache.invalidateAll()` or
    // `kbCache.scope("kb").invalidate()` to watch a loading state again.
    if (isDevMode()) {
      (globalThis as { kbCache?: DataCache }).kbCache = this;
    }
    // A different identity sees different data everywhere.
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      untracked(() => {
        if (uid !== this.owner) {
          this.owner = uid;
          this.invalidateAll();
        }
      });
    });
  }

  scope(name: CacheScopeName): CacheScope {
    let scope = this.scopes.get(name);
    if (!scope) {
      scope = new CacheScope(TTL_MS[name], (path) => this.api.get(path));
      this.scopes.set(name, scope);
    }
    return scope;
  }

  invalidateAll(): void {
    for (const scope of this.scopes.values()) {
      scope.invalidate();
    }
  }
}
