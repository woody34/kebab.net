import {
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { Router, RouterLink } from "@angular/router";
import { ApiError, ApiService, describeError, toastFailure } from "../api";
import { ArticlesStore } from "../articles";
import { DataCache } from "../data-cache";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { ArticleImageSize, VersionEntry, relativeWhen } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { VersionHistoryComponent } from "../shared/version-history.component";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";
import { KebabTitleStrategy } from "../shared/title-strategy";
import { SideNavComponent } from "./side-nav.component";
import { ToastStore } from "../shared/toast";
import { ViewTransitions } from "../shared/view-transitions";
import { HeroNameDirective } from "../shared/hero-name.directive";
import { ArticleSkeletonComponent } from "../shared/article-skeleton.component";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import { AutoGrowDirective } from "../shared/auto-grow.directive";

interface Byline {
  name: string;
  title?: string | null;
  photoUrl?: string | null;
  initials: string;
}

interface PublishedArticle {
  slug: string;
  title: string;
  category: string;
  body: string;
  version?: string | null;
  publishedAt?: string | null;
  stale: boolean;
  verification?: { outcome: string } | null;
  releaseChanges?: {
    previousVersion?: string | null;
    currentVersion?: string | null;
    changedSections: string[];
  } | null;
  versionHistory: VersionEntry[];
  byline?: Byline | null;
  images?: ArticleImageSize[];
}

@Component({
  selector: "kb-article",
  imports: [
    AutoGrowDirective,
    RouterLink,
    ArticleBodyComponent,
    AvatarComponent,
    VersionHistoryComponent,
    SideNavComponent,
    StatusBlockComponent,
    HeroNameDirective,
    ArticleSkeletonComponent,
    SlideIndicatorDirective,
  ],
  template: `
    <div class="kb-layout" [class.solo]="!tenant.copy().showSideNav">
      @if (tenant.copy().showSideNav) {
        <kb-side-nav />
      }
      <main
        id="kb-main"
        [class.is-loading]="loading()"
        [attr.aria-busy]="loading()"
      >
        @if (error()) {
          <div class="glass status-card">
            <kb-status
              kind="empty"
              [title]="error() ?? 'Unavailable'"
              lede="It may have been unpublished, or the link is out of date."
            >
              <a routerLink="/" class="primary">Back to the knowledge base</a>
            </kb-status>
          </div>
        } @else if (head()) {
          <nav class="crumb" aria-label="Breadcrumb">
            <a routerLink="/">{{ tenant.copy().knowledgeBaseTitle }}</a>
            <span>›</span>
            <a routerLink="/" [queryParams]="{ category: head()!.category }">{{
              head()!.category
            }}</a>
            <span>›</span>
            <span aria-current="page">{{ head()!.title }}</span>
          </nav>
          <div class="article-head">
            <a routerLink="/" class="back-link">← All articles</a>
            <div class="quiet-actions pill-group glass2 flat">
              <button
                type="button"
                class="quiet act-follow"
                [class.on]="subscribed()"
                [class.busy]="busy() === 'subscribe'"
                [class.animate]="pulse() === 'subscribe'"
                [disabled]="busy() !== null || !detail()"
                (click)="toggleSubscription()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <g class="fbell-body">
                    <path
                      d="M6.5 9a5.5 5.5 0 0 1 11 0c0 6 2.5 7.5 2.5 7.5H4S6.5 15 6.5 9"
                    />
                  </g>
                  <path
                    class="fbell-clapper"
                    d="M10.4 20.5a1.7 1.7 0 0 0 3.2 0"
                  />
                  <g class="fbell-badge">
                    <circle
                      class="badge-dot"
                      cx="18"
                      cy="6"
                      r="4.6"
                      stroke="none"
                    />
                    <path class="badge-plus" d="M18 3.9v4.2M15.9 6h4.2" />
                    <path class="badge-check" d="M15.9 6.2l1.4 1.4 2.6-2.8" />
                  </g>
                </svg>
                <span>{{
                  busy() === "subscribe"
                    ? subscribed()
                      ? "Updating…"
                      : "Following…"
                    : subscribed()
                      ? "Following"
                      : "Follow"
                }}</span>
              </button>
              <button
                type="button"
                class="quiet act-save"
                [class.on]="bookmarked()"
                [class.busy]="busy() === 'bookmark'"
                [class.animate]="pulse() === 'bookmark'"
                [disabled]="busy() !== null || !detail()"
                (click)="toggleBookmark()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linejoin="round"
                >
                  <path
                    class="star"
                    d="M12 3.4l2.6 5.4 5.9.9-4.3 4.1 1 5.9L12 16.9l-5.2 2.8 1-5.9-4.3-4.1 5.9-.9z"
                  />
                  <g class="star-sparkles" fill="currentColor" stroke="none">
                    <path
                      class="sparkle"
                      d="M20.2 1.6Q20.2 3.4 22 3.4Q20.2 3.4 20.2 5.2Q20.2 3.4 18.4 3.4Q20.2 3.4 20.2 1.6z"
                    />
                    <path
                      class="sparkle"
                      d="M3.4 2.4Q3.4 3.7 4.7 3.7Q3.4 3.7 3.4 5Q3.4 3.7 2.1 3.7Q3.4 3.7 3.4 2.4z"
                    />
                    <path
                      class="sparkle"
                      d="M22 11.6Q22 12.7 23.1 12.7Q22 12.7 22 13.8Q22 12.7 20.9 12.7Q22 12.7 22 11.6z"
                    />
                  </g>
                </svg>
                <span>{{
                  busy() === "bookmark"
                    ? bookmarked()
                      ? "Removing…"
                      : "Saving…"
                    : bookmarked()
                      ? "Saved"
                      : "Save"
                }}</span>
              </button>
              <button
                type="button"
                class="quiet act-print"
                [class.busy]="busy() === 'print'"
                [class.animate]="pulse() === 'print'"
                [disabled]="busy() !== null || !detail()"
                (click)="recordPrint()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <g class="print-sheet">
                    <path class="sheet-paper" d="M7.5 2.5h9v7h-9z" />
                    <path d="M10 5.2h4M10 7.4h2.5" />
                  </g>
                  <path
                    class="print-body"
                    d="M6.5 9.5h11a3 3 0 0 1 3 3v4H3.5v-4a3 3 0 0 1 3-3z"
                  />
                  <g class="print-out">
                    <path class="sheet-paper" d="M7.5 14.5h9v6h-9z" />
                    <path d="M10 17.5h4" />
                  </g>
                </svg>
                <span>{{ busy() === "print" ? "Preparing…" : "Print" }}</span>
              </button>
            </div>
          </div>
          <header class="article-top">
            <h1 class="article-title" kbHeroName="article-title">
              {{ head()!.title }}
            </h1>
            <div class="meta-row">
              <span class="eyebrow">{{ head()!.category }}</span>
              @if (detail()) {
                @if (detail()!.version) {
                  <span class="chip plain"
                    >Version {{ detail()!.version }}</span
                  >
                }
                @if (detail()!.publishedAt) {
                  <span class="chip ok">
                    Reviewed {{ relativeWhen(detail()!.publishedAt) }}
                  </span>
                }
                @if (tenant.copy().showStale || !detail()!.stale) {
                  <span class="chip" [class.stale]="detail()!.stale">
                    {{ freshness() }}
                  </span>
                }
              }
            </div>
          </header>
          <!-- Everything below the header slides in on an article swap. The
               header itself is animated by the view transition, so it must
               not sit inside this moving box (its group follows the live
               element and would move twice). -->
          <div
            class="article-flow"
            [class.swap-a]="vt.swap() > 0 && vt.swap() % 2 === 0"
            [class.swap-b]="vt.swap() % 2 === 1"
            [style.--swap-from]="vt.swapDir() === 'prev' ? '-56px' : '56px'"
          >
            @if (detail()) {
              <div class="fold-stack">
                @if (detail()!.byline; as byline) {
                  <div class="byline-card glass flat">
                    <kb-avatar
                      [photoUrl]="byline.photoUrl"
                      [initials]="byline.initials"
                      [name]="byline.name"
                    />
                    <div>
                      <p>
                        <strong
                          >Reviewed &amp; approved by {{ byline.name }}</strong
                        >
                        @if (byline.title) {
                          <span class="page-lede"> · {{ byline.title }}</span>
                        }
                      </p>
                      @if (detail()!.publishedAt) {
                        <p class="page-lede">
                          Approved {{ relativeWhen(detail()!.publishedAt) }}
                        </p>
                      }
                    </div>
                  </div>
                }
                @if (detail()!.releaseChanges; as changes) {
                  <div class="fold-card glass flat">
                    <button
                      type="button"
                      class="fold-btn"
                      [attr.aria-expanded]="changedOpen()"
                      (click)="changedOpen.set(!changedOpen())"
                    >
                      <svg
                        aria-hidden="true"
                        viewBox="0 0 20 20"
                        fill="none"
                        width="13"
                        height="13"
                      >
                        <path
                          d="m7.5 15 5-5-5-5"
                          stroke="currentColor"
                          stroke-width="1.8"
                          stroke-linecap="round"
                          stroke-linejoin="round"
                        />
                      </svg>
                      <span>What changed in this release</span>
                      <small>
                        {{ changes.previousVersion || "unversioned" }} →
                        {{ changes.currentVersion || "unversioned" }}
                      </small>
                    </button>
                    @if (changedOpen()) {
                      <div class="fold-body">
                        @if (changes.changedSections.length) {
                          <ul>
                            @for (
                              section of changes.changedSections;
                              track section
                            ) {
                              <li>{{ section }}</li>
                            }
                          </ul>
                        } @else {
                          <p>
                            Changes are detected automatically by comparing this
                            article to its previous published version.
                          </p>
                        }
                      </div>
                    }
                  </div>
                }
                <kb-version-history [versions]="detail()!.versionHistory" />
              </div>
              <kb-article-body
                [markdown]="detail()!.body"
                [images]="detail()!.images"
                [view]="view()"
              />
              <section class="helpful">
                <span>Was this article helpful?</span>
                <div class="pill-group segmented" kbSlideIndicator=".quiet.on">
                  <button
                    type="button"
                    class="quiet"
                    [class.on]="voted() === 'yes'"
                    [disabled]="busy() !== null"
                    (click)="vote(true)"
                  >
                    {{ busy() === "vote-yes" ? "Sending…" : "Yes" }}
                  </button>
                  <button
                    type="button"
                    class="quiet"
                    [class.on]="voted() === 'no'"
                    [disabled]="busy() !== null"
                    (click)="vote(false)"
                  >
                    {{ busy() === "vote-no" ? "Sending…" : "No" }}
                  </button>
                </div>
                @if (voteMessage()) {
                  <span class="page-lede">{{ voteMessage() }}</span>
                }
              </section>
              <section class="surface-card pad glass feedback-card">
                <h2>Send feedback</h2>
                <p class="page-lede">
                  Private note to the documentation team.
                  <strong>Do not include patient information.</strong>
                </p>
                <form
                  (submit)="sendFeedback($event)"
                  [attr.aria-busy]="busy() === 'feedback'"
                  style="margin-top: 14px"
                >
                  <label class="field">
                    <span>What should change?</span>
                    <textarea
                      kbAutoGrow
                      name="message"
                      rows="3"
                      required
                      [disabled]="busy() === 'feedback'"
                    ></textarea>
                  </label>
                  <button
                    type="submit"
                    class="primary"
                    [disabled]="busy() !== null"
                  >
                    {{ busy() === "feedback" ? "Sending…" : "Send" }}
                  </button>
                </form>
              </section>
            } @else {
              <kb-article-skeleton bodyOnly />
            }
          </div>
        } @else if (loading()) {
          <kb-article-skeleton />
        }
      </main>
    </div>
  `,
})
export class ArticlePage {
  readonly slug = input.required<string>();
  /** Screenshot open at full size (`?view=`), handed to the body. */
  readonly view = input<string>();

  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly toasts = inject(ToastStore);
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly vt = inject(ViewTransitions);
  private readonly store = inject(ArticlesStore);
  private readonly cache = inject(DataCache).scope("kb");
  private readonly reader = inject(DataCache).scope("reader");
  readonly detail = signal<PublishedArticle | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(true);
  readonly voteMessage = signal<string | null>(null);
  readonly voted = signal<"yes" | "no" | null>(null);
  readonly bookmarked = signal(false);
  readonly subscribed = signal(false);
  readonly changedOpen = signal(false);
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  /**
   * Title and category are known from the listing before the body arrives,
   * so the header (and the view-transition hero) renders immediately.
   */
  readonly head = computed<{ title: string; category: string } | null>(() => {
    const detail = this.detail();
    if (detail) return detail;
    const slug = this.slug();
    return this.store.articles().find((a) => a.slug === slug) ?? null;
  });

  readonly freshness = computed(() => {
    const article = this.detail();
    if (!article) return "";
    if (article.stale) return "Stale";
    if (article.verification?.outcome === "passed") return "Verified";
    return "Current";
  });

  private readonly titles = inject(KebabTitleStrategy);

  constructor() {
    // The route title is a placeholder until the record names itself.
    effect(() => {
      const head = this.head();
      if (head) {
        this.titles.setPageTitle(head.title);
      }
    });
    // The generated body always opens with an Overview section, which is the
    // one paragraph written to summarise the article.
    effect(() => {
      const body = this.detail()?.body;
      if (body) {
        this.titles.setPageDescription(overviewOf(body));
      }
    });
    effect(() => {
      const slug = this.slug();
      untracked(() => {
        this.vt.hero.set(slug);
        // Keep the current article visible while the next one loads so the
        // layout does not collapse to a skeleton and jump back.
        this.error.set(null);
        this.loading.set(true);
        this.voteMessage.set(null);
        this.voted.set(null);
        this.bookmarked.set(false);
        this.subscribed.set(false);
        this.changedOpen.set(false);
        void this.load(slug);
      });
    });
  }

  /**
   * Which action just changed state, so its icon runs its one-shot flourish
   * (bell ring, sparkles, printed page). Dropped for a frame first so the
   * same flourish can replay on the next toggle.
   */
  readonly pulse = signal<"subscribe" | "bookmark" | "print" | null>(null);

  private celebrate(kind: "subscribe" | "bookmark" | "print"): void {
    this.pulse.set(null);
    requestAnimationFrame(() => this.pulse.set(kind));
  }

  async toggleBookmark(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await runExclusive(this.busy, "bookmark", async () => {
      try {
        if (this.bookmarked()) {
          await this.api.delete(
            `/api/me/bookmarks/${encodeURIComponent(slug)}`,
          );
        } else {
          await this.api.post(`/api/me/bookmarks/${encodeURIComponent(slug)}`);
        }
        this.bookmarked.set(!this.bookmarked());
        this.celebrate("bookmark");
        this.reader.invalidate();
        this.toasts.success(
          this.bookmarked() ? "Article saved." : "Removed from saved.",
        );
      } catch (cause) {
        toastFailure(this.toasts, cause);
      }
    });
  }

  async toggleSubscription(): Promise<void> {
    const category = this.detail()?.category;
    if (!category) return;
    await runExclusive(this.busy, "subscribe", async () => {
      try {
        if (this.subscribed()) {
          await this.api.delete(
            `/api/me/subscriptions/${encodeURIComponent(category)}`,
          );
        } else {
          await this.api.post(
            `/api/me/subscriptions/${encodeURIComponent(category)}`,
          );
        }
        this.subscribed.set(!this.subscribed());
        this.celebrate("subscribe");
        this.reader.invalidate();
        this.toasts.success(
          this.subscribed()
            ? "Following this category."
            : "Stopped following this category.",
        );
      } catch (cause) {
        toastFailure(this.toasts, cause);
      }
    });
  }

  async recordPrint(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await runExclusive(this.busy, "print", async () => {
      try {
        await this.api.post(
          `/api/kb/articles/${encodeURIComponent(slug)}/print`,
        );
        this.celebrate("print");
        window.print();
      } catch (cause) {
        toastFailure(this.toasts, cause);
      }
    });
  }

  async sendFeedback(event: Event): Promise<void> {
    event.preventDefault();
    const slug = this.detail()?.slug;
    if (!slug) return;
    const form = event.target as HTMLFormElement;
    const data = new FormData(form);
    await runExclusive(this.busy, "feedback", async () => {
      try {
        await this.api.post(
          `/api/kb/articles/${encodeURIComponent(slug)}/feedback`,
          { message: String(data.get("message") ?? "") },
        );
        form.reset();
        this.toasts.success("Feedback sent.");
      } catch (cause) {
        toastFailure(this.toasts, cause);
      }
    });
  }

  async vote(helpful: boolean): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await runExclusive(
      this.busy,
      helpful ? "vote-yes" : "vote-no",
      async () => {
        try {
          await this.api.post(
            `/api/kb/articles/${encodeURIComponent(slug)}/helpfulness`,
            { helpful },
          );
          this.voted.set(helpful ? "yes" : "no");
          this.voteMessage.set("Thanks, recorded.");
        } catch (cause) {
          this.voteMessage.set("Could not record that vote.");
          toastFailure(this.toasts, cause);
        }
      },
    );
  }

  private async load(slug: string): Promise<void> {
    const path = `/api/kb/articles/${encodeURIComponent(slug)}`;
    const cached = this.cache.peek<PublishedArticle>(path);
    if (cached) {
      // Paint what we have straight away; a stale copy refreshes behind it.
      this.detail.set(cached.value);
      this.error.set(null);
      this.loading.set(false);
      if (cached.fresh) {
        await this.loadReaderState(slug);
        return;
      }
    } else {
      this.loading.set(true);
    }
    try {
      const fresh = await this.cache.get<PublishedArticle>(path);
      if (this.slug() !== slug) {
        return;
      }
      this.detail.set(fresh);
      this.error.set(null);
    } catch (cause) {
      if (this.slug() !== slug) {
        return;
      }
      this.detail.set(null);
      if (cause instanceof ApiError && cause.status === 404) {
        // Full-page 404; the address stays in the bar so it can be shown.
        void this.router.navigate(["/not-found"], {
          skipLocationChange: true,
        });
        return;
      }
      this.error.set(describeError(cause));
      return;
    } finally {
      if (this.slug() === slug) {
        this.loading.set(false);
      }
    }
    await this.loadReaderState(slug);
  }

  private async loadReaderState(slug: string): Promise<void> {
    try {
      const [bookmarks, subscriptions] = await Promise.all([
        this.reader.get<{ slug: string }[]>("/api/me/bookmarks"),
        this.reader.get<{ category: string }[]>("/api/me/subscriptions"),
      ]);
      this.bookmarked.set(bookmarks.some((item) => item.slug === slug));
      this.subscribed.set(
        subscriptions.some((item) => item.category === this.detail()?.category),
      );
    } catch {
      // Bookmark/subscription state is decorative; the article still renders.
    }
  }
}

/**
 * Pull the Overview paragraph out of a generated article body. Anything else
 * (a body that lost its Overview, or one that leads with a fenced descriptor)
 * falls back to the route's own description.
 */
function overviewOf(markdown: string): string | null {
  const match = /^##\s+Overview\s*\n+([^\n]+)/m.exec(markdown);
  return match?.[1]?.trim() || null;
}
