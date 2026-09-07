import {
  Service,
  Signal,
  WritableSignal,
  effect,
  inject,
  isDevMode,
  signal,
  untracked,
} from "@angular/core";
import { ApiService } from "./api.service";
import { SessionStore } from "./session.service";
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

export interface LoadOptions {
  /** Raised while nothing is painted and the network is being consulted. */
  loading?: WritableSignal<boolean>;
  /** Refresh behind whatever is shown; never raise `loading`. */
  quiet?: boolean;
  /** From `Latest.begin()`: false once a newer load has started. */
  current?: () => boolean;
}

export interface LoadOutcome {
  /** Something (cached or fresh) reached `apply`. */
  painted: boolean;
  /** The network failure, if the fresh read failed and still mattered. */
  error: unknown;
  /** A newer load began first; nothing after the fetch was applied. */
  superseded: boolean;
}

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
   * Stale-while-revalidate: paint whatever is cached at once, then paint a
   * fresh copy if the cached one was missing or stale. Owns the `loading`
   * flag while nothing is painted, and steps aside when `current()` says a
   * newer load has begun. Never throws: the outcome says whether anything
   * was painted and carries the failure, so the caller decides what an
   * error means for a page that may already show the last known value.
   */
  async load<T>(
    path: string,
    apply: (value: T) => void,
    options: LoadOptions = {},
  ): Promise<LoadOutcome> {
    const current = options.current ?? (() => true);
    const hit = this.peek<T>(path);
    let painted = false;
    if (hit) {
      apply(hit.value);
      painted = true;
      options.loading?.set(false);
      if (hit.fresh) {
        return { painted, error: null, superseded: false };
      }
    } else if (!options.quiet) {
      options.loading?.set(true);
    }
    try {
      const value = await this.get<T>(path);
      if (!current()) {
        return { painted, error: null, superseded: true };
      }
      apply(value);
      return { painted: true, error: null, superseded: false };
    } catch (error) {
      if (!current()) {
        return { painted, error: null, superseded: true };
      }
      return { painted, error, superseded: false };
    } finally {
      if (current()) {
        options.loading?.set(false);
      }
    }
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

@Service()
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
