import { Service, computed, inject } from "@angular/core";
import { ApiService, toastFailure } from "../api.service";
import { DataCache } from "../data-cache.service";
import { SessionStore } from "../session.service";
import { ToastStore } from "../shared/toast.service";
import {
  cachedResource,
  firstLoad,
  settled,
  valueOr,
} from "../shared/cached-resource";

const BOOKMARKS = "/api/me/bookmarks";
const SUBSCRIPTIONS = "/api/me/subscriptions";

const NO_BOOKMARKS: { slug: string }[] = [];
const NO_SUBSCRIPTIONS: { category: string }[] = [];

/**
 * What the signed-in reader has done with the knowledge base: the articles
 * they saved, the categories they follow, and the per-article actions
 * (helpfulness vote, feedback, print). One copy for the listing's Saved
 * filter and the article page's buttons, re-read whenever the reader cache
 * is invalidated or the identity changes.
 *
 * A failed read is not reported: reader state is decorative, and the last
 * known lists stay on screen rather than emptying the Saved filter.
 */
@Service()
export class ReaderStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly cache = inject(DataCache).scope("reader");

  private readonly signedIn = computed(() => !!this.session.identity());
  private readonly saved = cachedResource(
    this.cache,
    () => (this.signedIn() ? BOOKMARKS : undefined),
    NO_BOOKMARKS,
  );
  private readonly followed = cachedResource(
    this.cache,
    () => (this.signedIn() ? SUBSCRIPTIONS : undefined),
    NO_SUBSCRIPTIONS,
  );
  private readonly savedRows = valueOr(this.saved, NO_BOOKMARKS);
  private readonly followedRows = valueOr(this.followed, NO_SUBSCRIPTIONS);

  readonly bookmarks = computed<ReadonlySet<string>>(
    () => new Set(this.savedRows().map((row) => row.slug)),
  );
  readonly subscriptions = computed<ReadonlySet<string>>(
    () => new Set(this.followedRows().map((row) => row.category)),
  );
  /** A first read is in flight and nothing is cached to show meanwhile. */
  readonly loading = firstLoad(this.saved, this.followed);
  /** The lists have been read at least once, so a count of them means something. */
  readonly known = settled(this.saved, this.followed);

  readonly savedCount = computed(() => this.bookmarks().size);

  isBookmarked(slug: string | null | undefined): boolean {
    return !!slug && this.bookmarks().has(slug);
  }

  isSubscribed(category: string | null | undefined): boolean {
    return !!category && this.subscriptions().has(category);
  }

  /**
   * Save or unsave; resolves to the new state, or null if it failed. The
   * new state shows at once and the server is told behind it; a refusal
   * puts the old state back.
   */
  async toggleBookmark(slug: string): Promise<boolean | null> {
    const path = `${BOOKMARKS}/${encodeURIComponent(slug)}`;
    const saved = !this.isBookmarked(slug);
    this.showBookmark(slug, saved);
    try {
      await (saved ? this.api.post(path) : this.api.delete(path));
    } catch (cause) {
      this.showBookmark(slug, !saved);
      toastFailure(this.toasts, cause);
      return null;
    }
    // Invalidating re-reads the server's copy behind the shown state
    // without blanking the list on the way.
    this.cache.invalidate();
    this.toasts.success(saved ? "Article saved." : "Removed from saved.");
    return saved;
  }

  /** Follow or unfollow a category; resolves to the new state, or null. */
  async toggleSubscription(category: string): Promise<boolean | null> {
    const path = `${SUBSCRIPTIONS}/${encodeURIComponent(category)}`;
    const following = !this.isSubscribed(category);
    this.showSubscription(category, following);
    try {
      await (following ? this.api.post(path) : this.api.delete(path));
    } catch (cause) {
      this.showSubscription(category, !following);
      toastFailure(this.toasts, cause);
      return null;
    }
    this.cache.invalidate();
    this.toasts.success(
      following
        ? "Following this category."
        : "Stopped following this category.",
    );
    return following;
  }

  private showBookmark(slug: string, saved: boolean): void {
    if (this.saved.hasValue()) {
      this.saved.set(rowsWith(this.saved.value(), { slug }, "slug", saved));
    }
  }

  private showSubscription(category: string, following: boolean): void {
    if (this.followed.hasValue()) {
      this.followed.set(
        rowsWith(this.followed.value(), { category }, "category", following),
      );
    }
  }

  async vote(slug: string, helpful: boolean): Promise<boolean> {
    try {
      await this.api.post(
        `/api/kb/articles/${encodeURIComponent(slug)}/helpfulness`,
        { helpful },
      );
      return true;
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
  }

  async sendFeedback(slug: string, message: string): Promise<boolean> {
    try {
      await this.api.post(
        `/api/kb/articles/${encodeURIComponent(slug)}/feedback`,
        { message },
      );
      this.toasts.success("Feedback sent.");
      return true;
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
  }

  /** Record the print before the browser's own dialog opens. */
  async recordPrint(slug: string): Promise<boolean> {
    try {
      await this.api.post(`/api/kb/articles/${encodeURIComponent(slug)}/print`);
      return true;
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
  }
}

/** The rows with `row` added or removed, matched on `key`. */
function rowsWith<T, K extends keyof T>(
  rows: readonly T[],
  row: T,
  key: K,
  present: boolean,
): T[] {
  const without = rows.filter((existing) => existing[key] !== row[key]);
  return present ? [...without, row] : without;
}
