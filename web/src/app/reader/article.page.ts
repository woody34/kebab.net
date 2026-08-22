import { CommonModule } from "@angular/common";
import { Component, inject, signal } from "@angular/core";
import { ActivatedRoute, RouterLink } from "@angular/router";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

interface Byline {
  name: string;
  title?: string | null;
  photoUrl?: string | null;
  initials: string;
}

interface PublishedArticle {
  articleId: string;
  slug: string;
  title: string;
  category: string;
  body: string;
  version?: string | null;
  publishedAt?: string | null;
  tags: string[];
  stale: boolean;
  verification?: { outcome: string } | null;
  releaseChanges?: {
    previousVersion?: string | null;
    currentVersion?: string | null;
    changedSections: string[];
  } | null;
  versionHistory: {
    version?: string | null;
    publishedAt: string;
    current: boolean;
  }[];
  byline?: Byline | null;
}

@Component({
  selector: "kb-article",
  standalone: true,
  imports: [CommonModule, RouterLink, ArticleBodyComponent],
  template: `
    <article class="page article">
      @if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (detail()) {
        <nav class="lede">
          <a routerLink="/">Knowledge base</a>
          <span> / {{ detail()!.category }} / {{ detail()!.title }}</span>
        </nav>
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
              <span
                class="avatar"
                [style.background-image]="
                  byline.photoUrl ? 'url(' + byline.photoUrl + ')' : null
                "
              >
                @if (!byline.photoUrl) {
                  {{ byline.initials }}
                }
              </span>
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

        @if (detail()!.versionHistory.length) {
          <section class="card">
            <h2>Version history</h2>
            <ul>
              @for (
                version of detail()!.versionHistory;
                track version.publishedAt
              ) {
                <li>
                  {{ version.version || "unversioned" }} ·
                  {{ version.publishedAt }}
                </li>
              }
            </ul>
          </section>
        }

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
  private readonly route = inject(ActivatedRoute);
  private readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly detail = signal<PublishedArticle | null>(null);
  readonly error = signal<string | null>(null);
  readonly voteMessage = signal<string | null>(null);
  readonly bookmarked = signal(false);
  readonly subscribed = signal(false);

  constructor() {
    const slug = this.route.snapshot.paramMap.get("slug") ?? "";
    void this.load(slug);
  }

  documentId(): string {
    const prefix = this.tenant.config()?.docIdPrefix ?? "KB";
    return `${prefix}-${this.detail()?.slug ?? ""}`;
  }

  freshness(): string {
    const article = this.detail();
    if (!article) return "";
    if (article.stale) return "Stale";
    if (article.verification?.outcome === "passed") return "Verified";
    return "Unverified";
  }

  async toggleBookmark(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    const method = this.bookmarked() ? "DELETE" : "POST";
    const response = await fetch(
      `/api/me/bookmarks/${encodeURIComponent(slug)}`,
      {
        method,
        headers: this.session.headers(),
      },
    );
    if (response.ok) this.bookmarked.set(!this.bookmarked());
  }

  async toggleSubscription(): Promise<void> {
    const category = this.detail()?.category;
    if (!category) return;
    const method = this.subscribed() ? "DELETE" : "POST";
    const response = await fetch(
      `/api/me/subscriptions/${encodeURIComponent(category)}`,
      {
        method,
        headers: this.session.headers(),
      },
    );
    if (response.ok) this.subscribed.set(!this.subscribed());
  }

  async recordPrint(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await fetch(`/api/kb/articles/${encodeURIComponent(slug)}/print`, {
      method: "POST",
      headers: this.session.headers(),
    });
  }

  async sendFeedback(event: Event): Promise<void> {
    event.preventDefault();
    const slug = this.detail()?.slug;
    if (!slug) return;
    const form = new FormData(event.target as HTMLFormElement);
    await fetch(`/api/kb/articles/${encodeURIComponent(slug)}/feedback`, {
      method: "POST",
      headers: this.session.headers(),
      body: JSON.stringify({ message: String(form.get("message") ?? "") }),
    });
    (event.target as HTMLFormElement).reset();
  }

  async vote(helpful: boolean): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    const response = await fetch(
      `/api/kb/articles/${encodeURIComponent(slug)}/helpfulness`,
      {
        method: "POST",
        headers: this.session.headers(),
        body: JSON.stringify({ helpful }),
      },
    );
    this.voteMessage.set(
      response.ok ? "Thanks for the feedback." : "Could not record that vote.",
    );
  }

  private async load(slug: string): Promise<void> {
    const response = await fetch(
      `/api/kb/articles/${encodeURIComponent(slug)}`,
      {
        headers: this.session.headers(),
      },
    );
    if (!response.ok) {
      this.error.set(
        response.status === 404
          ? "Article not found."
          : "Could not load article.",
      );
      return;
    }
    this.detail.set(await response.json());
    const [bookmarks, subscriptions] = await Promise.all([
      fetch("/api/me/bookmarks", { headers: this.session.headers() }),
      fetch("/api/me/subscriptions", { headers: this.session.headers() }),
    ]);
    if (bookmarks.ok) {
      const saved = (await bookmarks.json()) as { slug: string }[];
      this.bookmarked.set(saved.some((item) => item.slug === slug));
    }
    if (subscriptions.ok) {
      const followed = (await subscriptions.json()) as { category: string }[];
      this.subscribed.set(
        followed.some((item) => item.category === this.detail()?.category),
      );
    }
  }
}
