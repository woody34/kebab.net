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
import { VersionEntry } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { VersionHistoryComponent } from "../shared/version-history.component";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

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
  ],
  template: `
    <article class="page article">
      @if (session.signedOut()) {
        <p class="lede">
          Paste a session token under
          <a routerLink="/account">Account → Session</a>.
        </p>
      } @else if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (detail()) {
        <nav class="lede">
          <a routerLink="/">Knowledge base</a>
          <span> / {{ detail()!.category }} / {{ detail()!.title }}</span>
        </nav>
        @if (actionError()) {
          <p class="error">
            {{ actionError() }}
            <button type="button" class="ghost" (click)="actionError.set(null)">
              Dismiss
            </button>
          </p>
        }
        <header>
          <div class="chips">
            <span class="chip">{{ documentId() }}</span>
            <span class="chip">{{ detail()!.category }}</span>
            @if (detail()!.version) {
              <span class="chip">v{{ detail()!.version }}</span>
            }
            @if (detail()!.publishedAt) {
              <span class="chip">Reviewed {{ detail()!.publishedAt }}</span>
            }
            <span class="chip" [class.stale]="detail()!.stale">
              {{ freshness() }}
            </span>
          </div>
          <h1>{{ detail()!.title }}</h1>
          @if (detail()!.byline; as byline) {
            <p class="lede byline">
              <kb-avatar
                [photoUrl]="byline.photoUrl"
                [initials]="byline.initials"
                [name]="byline.name"
              />
              {{ byline.name }}
              @if (byline.title) {
                , {{ byline.title }}
              }
            </p>
          }
        </header>

        @if (detail()!.releaseChanges; as changes) {
          <details class="card">
            <summary>What changed in this release</summary>
            <p>
              {{ changes.previousVersion || "—" }} →
              {{ changes.currentVersion || "—" }}
            </p>
            <ul>
              @for (section of changes.changedSections; track section) {
                <li>{{ section }}</li>
              }
            </ul>
          </details>
        }

        <kb-version-history [versions]="detail()!.versionHistory" />

        <div class="row">
          <button type="button" class="ghost" (click)="toggleBookmark()">
            {{ bookmarked() ? "Bookmarked" : "Bookmark" }}
          </button>
          <button type="button" class="ghost" (click)="toggleSubscription()">
            {{ subscribed() ? "Following category" : "Follow category" }}
          </button>
          <button type="button" class="ghost" (click)="recordPrint()">
            Record print copy
          </button>
        </div>

        <kb-article-body [markdown]="detail()!.body" />

        <section class="card">
          <h2>Was this helpful?</h2>
          <div class="row">
            <button type="button" (click)="vote(true)">Yes</button>
            <button type="button" class="ghost" (click)="vote(false)">
              No
            </button>
            @if (voteMessage()) {
              <span>{{ voteMessage() }}</span>
            }
          </div>
        </section>

        <section class="card">
          <h2>Send feedback</h2>
          <form (submit)="sendFeedback($event)">
            <label
              >What should change? <textarea name="message" required></textarea>
            </label>
            <button type="submit">Send</button>
          </form>
        </section>
      }
    </article>
  `,
})
export class ArticlePage {
  readonly slug = input.required<string>();

  private readonly api = inject(ApiService);
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly detail = signal<PublishedArticle | null>(null);
  readonly error = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly voteMessage = signal<string | null>(null);
  readonly bookmarked = signal(false);
  readonly subscribed = signal(false);

  readonly documentId = computed(() => {
    const prefix = this.tenant.config()?.docIdPrefix ?? "KB";
    return `${prefix}-${this.detail()?.slug ?? ""}`;
  });

  readonly freshness = computed(() => {
    const article = this.detail();
    if (!article) return "";
    if (article.stale) return "Stale";
    if (article.verification?.outcome === "passed") return "Verified";
    return "Unverified";
  });

  constructor() {
    effect(() => {
      const slug = this.slug();
      untracked(() => {
        this.detail.set(null);
        this.error.set(null);
        this.actionError.set(null);
        this.voteMessage.set(null);
        this.bookmarked.set(false);
        this.subscribed.set(false);
        void this.load(slug);
      });
    });
  }

  async toggleBookmark(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    try {
      if (this.bookmarked()) {
        await this.api.delete(`/api/me/bookmarks/${encodeURIComponent(slug)}`);
      } else {
        await this.api.post(`/api/me/bookmarks/${encodeURIComponent(slug)}`);
      }
      this.bookmarked.set(!this.bookmarked());
    } catch (cause) {
      this.actionError.set(describeError(cause));
    }
  }

  async toggleSubscription(): Promise<void> {
    const category = this.detail()?.category;
    if (!category) return;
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
  }

  async recordPrint(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    try {
      await this.api.post(`/api/kb/articles/${encodeURIComponent(slug)}/print`);
    } catch (cause) {
      this.actionError.set(describeError(cause));
    }
  }

  async sendFeedback(event: Event): Promise<void> {
    event.preventDefault();
    const slug = this.detail()?.slug;
    if (!slug) return;
    const form = event.target as HTMLFormElement;
    const data = new FormData(form);
    try {
      await this.api.post(
        `/api/kb/articles/${encodeURIComponent(slug)}/feedback`,
        { message: String(data.get("message") ?? "") },
      );
      form.reset();
    } catch (cause) {
      this.actionError.set(describeError(cause));
    }
  }

  async vote(helpful: boolean): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    try {
      await this.api.post(
        `/api/kb/articles/${encodeURIComponent(slug)}/helpfulness`,
        { helpful },
      );
      this.voteMessage.set("Thanks for the feedback.");
    } catch {
      this.voteMessage.set("Could not record that vote.");
    }
  }

  private async load(slug: string): Promise<void> {
    try {
      this.detail.set(
        await this.api.get<PublishedArticle>(
          `/api/kb/articles/${encodeURIComponent(slug)}`,
        ),
      );
    } catch (cause) {
      this.error.set(
        cause instanceof ApiError && cause.status === 404
          ? "Article not found."
          : describeError(cause),
      );
      return;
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
