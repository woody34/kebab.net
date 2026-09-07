import {
  Service,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, toastFailure } from "../api.service";
import { DataCache } from "../data-cache.service";
import { SessionStore } from "../session.service";
import { Latest } from "../shared/latest";
import { ToastStore } from "../shared/toast.service";

/**
 * What the signed-in reader has done with the knowledge base: the articles
 * they saved, the categories they follow, and the per-article actions
 * (helpfulness vote, feedback, print). One copy for the listing's Saved
 * filter and the article page's buttons, re-read whenever the reader cache
 * is invalidated or the identity changes.
 */
@Service()
export class ReaderStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly cache = inject(DataCache).scope("reader");
  private readonly latest = new Latest();

  readonly bookmarks = signal<ReadonlySet<string>>(new Set());
  readonly subscriptions = signal<ReadonlySet<string>>(new Set());
  /** The lists have been read at least once this session. */
  readonly known = signal(false);
  /** A first read is in flight and nothing is cached to show meanwhile. */
  readonly loading = signal(false);

  readonly savedCount = computed(() => this.bookmarks().size);

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      this.cache.version();
      untracked(() => void this.load(uid));
    });
  }

  isBookmarked(slug: string | null | undefined): boolean {
    return !!slug && this.bookmarks().has(slug);
  }

  isSubscribed(category: string | null | undefined): boolean {
    return !!category && this.subscriptions().has(category);
  }

  /** Save or unsave; resolves to the new state, or null if it failed. */
  async toggleBookmark(slug: string): Promise<boolean | null> {
    const path = `/api/me/bookmarks/${encodeURIComponent(slug)}`;
    const saved = !this.isBookmarked(slug);
    try {
      await (saved ? this.api.post(path) : this.api.delete(path));
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return null;
    }
    this.bookmarks.update((set) => toggled(set, slug, saved));
    this.cache.invalidate();
    this.toasts.success(saved ? "Article saved." : "Removed from saved.");
    return saved;
  }

  /** Follow or unfollow a category; resolves to the new state, or null. */
  async toggleSubscription(category: string): Promise<boolean | null> {
    const path = `/api/me/subscriptions/${encodeURIComponent(category)}`;
    const following = !this.isSubscribed(category);
    try {
      await (following ? this.api.post(path) : this.api.delete(path));
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return null;
    }
    this.subscriptions.update((set) => toggled(set, category, following));
    this.cache.invalidate();
    this.toasts.success(
      following
        ? "Following this category."
        : "Stopped following this category.",
    );
    return following;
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

  private async load(uid: string | null): Promise<void> {
    const current = this.latest.begin();
    if (!uid) {
      this.bookmarks.set(new Set());
      this.subscriptions.set(new Set());
      this.known.set(false);
      this.loading.set(false);
      return;
    }
    const nothingCached =
      !this.cache.peek("/api/me/bookmarks") &&
      !this.cache.peek("/api/me/subscriptions");
    if (nothingCached && !this.known()) {
      this.loading.set(true);
    }
    const shared = { quiet: true, current };
    const [bookmarks, subscriptions] = await Promise.all([
      this.cache.load<{ slug: string }[]>(
        "/api/me/bookmarks",
        (items) => this.bookmarks.set(new Set(items.map((item) => item.slug))),
        shared,
      ),
      this.cache.load<{ category: string }[]>(
        "/api/me/subscriptions",
        (items) =>
          this.subscriptions.set(new Set(items.map((item) => item.category))),
        shared,
      ),
    ]);
    if (!current()) {
      return;
    }
    this.loading.set(false);
    // Reader state is decorative: a failed read leaves the last known lists.
    if (bookmarks.painted || subscriptions.painted) {
      this.known.set(true);
    }
  }
}

function toggled(
  set: ReadonlySet<string>,
  value: string,
  on: boolean,
): ReadonlySet<string> {
  const next = new Set(set);
  if (on) {
    next.add(value);
  } else {
    next.delete(value);
  }
  return next;
}
