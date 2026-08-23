import {
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiError, ApiService, describeError } from "../api";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { VersionEntry, relativeWhen } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { VersionHistoryComponent } from "../shared/version-history.component";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";
import { SideNavComponent } from "./side-nav.component";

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
}

@Component({
  selector: "kb-article",
  imports: [
    RouterLink,
    ArticleBodyComponent,
    AvatarComponent,
    VersionHistoryComponent,
    SideNavComponent,
    StatusBlockComponent,
  ],
  template: `
    <div class="kb-layout" [class.solo]="!tenant.copy().showSideNav">
      @if (tenant.copy().showSideNav) {
        <kb-side-nav />
      }
      <article>
        @if (loading()) {
          <kb-status kind="loading" title="Loading article" />
        } @else if (error()) {
          <kb-status
            kind="empty"
            [title]="error() ?? 'Unavailable'"
            lede="It may have been unpublished, or the link is out of date."
          >
            <a routerLink="/" class="primary">Back to the knowledge base</a>
          </kb-status>
        } @else if (detail()) {
          <nav class="crumb" aria-label="Breadcrumb">
            <a routerLink="/">KB</a>
            <span>›</span>
            <a routerLink="/">{{ detail()!.category }}</a>
            <span>›</span>
            <span aria-current="page">{{ detail()!.title }}</span>
          </nav>
          @if (actionError()) {
            <p class="error">
              {{ actionError() }}
              <button
                type="button"
                class="linkish"
                (click)="actionError.set(null)"
              >
                Dismiss
              </button>
            </p>
          }
          <div class="article-head">
            <a routerLink="/">← All articles</a>
            <div class="quiet-actions">
              <button
                type="button"
                class="quiet"
                [class.on]="subscribed()"
                [disabled]="busy() !== null"
                (click)="toggleSubscription()"
              >
                {{
                  busy() === "subscribe"
                    ? subscribed()
                      ? "Updating…"
                      : "Following…"
                    : subscribed()
                      ? "Following"
                      : "Follow updates"
                }}
              </button>
              <button
                type="button"
                class="quiet"
                [class.on]="bookmarked()"
                [disabled]="busy() !== null"
                (click)="toggleBookmark()"
              >
                {{
                  busy() === "bookmark"
                    ? bookmarked()
                      ? "Removing…"
                      : "Saving…"
                    : bookmarked()
                      ? "Saved"
                      : "☆ Save"
                }}
              </button>
              <button
                type="button"
                class="quiet"
                [disabled]="busy() !== null"
                (click)="recordPrint()"
              >
                {{ busy() === "print" ? "Preparing…" : "Print" }}
              </button>
            </div>
          </div>
          <h1 class="article-title">{{ detail()!.title }}</h1>
          <div class="meta-row">
            <span class="eyebrow">{{ detail()!.category }}</span>
            @if (detail()!.version) {
              <span class="chip outline">Version {{ detail()!.version }}</span>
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
            <span class="chip outline">{{ documentId() }}</span>
          </div>
          @if (detail()!.byline; as byline) {
            <div class="byline-card">
              <kb-avatar
                [photoUrl]="byline.photoUrl"
                [initials]="byline.initials"
                [name]="byline.name"
              />
              <div>
                <p>
                  <strong>Reviewed &amp; approved by {{ byline.name }}</strong>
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
          <div class="fold-stack">
            @if (detail()!.releaseChanges; as changes) {
              <div class="fold-card">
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
                      stroke="#888a8b"
                      stroke-width="1.8"
                      stroke-linecap="round"
                      stroke-linejoin="round"
                    />
                  </svg>
                  <span>What changed in this release</span>
                  <small>
                    {{ changes.previousVersion || "—" }} →
                    {{ changes.currentVersion || "—" }}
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
          <kb-article-body [markdown]="detail()!.body" />
          <section class="helpful">
            <span>Was this article helpful?</span>
            <button
              type="button"
              class="quiet"
              [disabled]="busy() !== null"
              (click)="vote(true)"
            >
              {{ busy() === "vote-yes" ? "Sending…" : "Yes" }}
            </button>
            <button
              type="button"
              class="quiet"
              [disabled]="busy() !== null"
              (click)="vote(false)"
            >
              {{ busy() === "vote-no" ? "Sending…" : "No" }}
            </button>
            @if (voteMessage()) {
              <span class="page-lede">{{ voteMessage() }}</span>
            }
          </section>
          <section class="surface-card pad">
            <h2 class="page-title">Send feedback</h2>
            <p class="page-lede">
              Private note to the documentation team. Do not include patient
              information.
            </p>
            <form
              (submit)="sendFeedback($event)"
              [attr.aria-busy]="busy() === 'feedback'"
            >
              <label class="field">
                <span>What should change?</span>
                <textarea
                  name="message"
                  rows="3"
                  required
                  [disabled]="busy() === 'feedback'"
                ></textarea>
              </label>
              <button
                type="submit"
                class="primary"
                style="margin-top: 14px"
                [disabled]="busy() !== null"
              >
                {{ busy() === "feedback" ? "Sending…" : "Send" }}
              </button>
            </form>
          </section>
        }
      </article>
    </div>
  `,
})
export class ArticlePage {
  readonly slug = input.required<string>();

  private readonly api = inject(ApiService);
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly detail = signal<PublishedArticle | null>(null);
  readonly error = signal<string | null>(null);
  readonly loading = signal(true);
  readonly actionError = signal<string | null>(null);
  readonly voteMessage = signal<string | null>(null);
  readonly bookmarked = signal(false);
  readonly subscribed = signal(false);
  readonly changedOpen = signal(false);
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  readonly documentId = computed(() => {
    const prefix = this.tenant.config()?.docIdPrefix ?? "KB";
    return `${prefix}-${this.detail()?.slug ?? ""}`;
  });

  readonly freshness = computed(() => {
    const article = this.detail();
    if (!article) return "";
    if (article.stale) return "Stale";
    if (article.verification?.outcome === "passed") return "Verified";
    return "Current";
  });

  constructor() {
    effect(() => {
      const slug = this.slug();
      untracked(() => {
        this.detail.set(null);
        this.error.set(null);
        this.loading.set(true);
        this.actionError.set(null);
        this.voteMessage.set(null);
        this.bookmarked.set(false);
        this.subscribed.set(false);
        this.changedOpen.set(false);
        void this.load(slug);
      });
    });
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
      } catch (cause) {
        this.actionError.set(describeError(cause));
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
      } catch (cause) {
        this.actionError.set(describeError(cause));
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
        window.print();
      } catch (cause) {
        this.actionError.set(describeError(cause));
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
        this.voteMessage.set("Feedback sent.");
      } catch (cause) {
        this.actionError.set(describeError(cause));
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
          this.voteMessage.set("Thanks for the feedback.");
        } catch {
          this.voteMessage.set("Could not record that vote.");
        }
      },
    );
  }

  private async load(slug: string): Promise<void> {
    this.loading.set(true);
    try {
      this.detail.set(
        await this.api.get<PublishedArticle>(
          `/api/kb/articles/${encodeURIComponent(slug)}`,
        ),
      );
      this.error.set(null);
    } catch (cause) {
      this.error.set(
        cause instanceof ApiError && cause.status === 404
          ? "Article not found."
          : describeError(cause),
      );
      return;
    } finally {
      this.loading.set(false);
    }
    await this.loadReaderState(slug);
  }

  private async loadReaderState(slug: string): Promise<void> {
    try {
      const [bookmarks, subscriptions] = await Promise.all([
        this.api.get<{ slug: string }[]>("/api/me/bookmarks"),
        this.api.get<{ category: string }[]>("/api/me/subscriptions"),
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
