import { Component, computed, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiError, ApiService, describeError } from "../api";
import { SessionStore } from "../session";

interface ReviewQueueItem {
  articleId: string;
  title: string;
  status: string;
}

interface ReviewQueue {
  inReview: ReviewQueueItem[];
  awaitingPublish: ReviewQueueItem[];
  needsReverification: ReviewQueueItem[];
}

@Component({
  selector: "kb-review-queue",
  imports: [RouterLink],
  template: `
    <section class="page">
      <header class="page-head">
        <div>
          <h1>Review queue</h1>
          <p class="lede">
            In review, approved drafts, and articles that need re-verification.
          </p>
        </div>
        @if (session.mayAdmin()) {
          <button type="button" (click)="publishAll()">Publish all</button>
        }
      </header>
      @if (session.signedOut()) {
        <p class="lede">
          Paste a session token under
          <a routerLink="/account">Account → Session</a>.
        </p>
      } @else {
        @if (error()) {
          <p class="error">{{ error() }}</p>
        }
        @if (message()) {
          <p>{{ message() }}</p>
        }
        @for (group of groups(); track group.title) {
          <section>
            <h2>{{ group.title }} ({{ group.items.length }})</h2>
            <ul>
              @for (item of group.items; track item.articleId) {
                <li>
                  <a [routerLink]="['/reviews', item.articleId]" class="row">
                    <span>{{ item.title }}</span>
                    <span>{{ item.status }} ›</span>
                  </a>
                </li>
              }
            </ul>
          </section>
        }
      }
    </section>
  `,
})
export class ReviewQueuePage {
  readonly session = inject(SessionStore);
  private readonly api = inject(ApiService);
  readonly queue = signal<ReviewQueue>({
    inReview: [],
    awaitingPublish: [],
    needsReverification: [],
  });
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);

  readonly groups = computed(() => {
    const queue = this.queue();
    return [
      { title: "In review", items: queue.inReview },
      { title: "Approved awaiting publish", items: queue.awaitingPublish },
      { title: "Needs re-verification", items: queue.needsReverification },
    ];
  });

  constructor() {
    void this.load();
  }

  async publishAll(): Promise<void> {
    let published = 0;
    let failed = 0;
    for (const item of this.queue().awaitingPublish) {
      try {
        await this.api.post(`/api/articles/${item.articleId}/publish`);
        published += 1;
      } catch {
        failed += 1;
      }
    }
    this.message.set(
      failed === 0
        ? `Published ${published} article(s).`
        : `Published ${published} article(s), ${failed} failed.`,
    );
    await this.load();
  }

  private async load(): Promise<void> {
    try {
      this.queue.set(await this.api.get<ReviewQueue>("/api/reviews"));
      this.error.set(null);
    } catch (cause) {
      this.error.set(
        cause instanceof ApiError &&
          (cause.status === 401 || cause.status === 403)
          ? "Review queue is restricted to reviewers and admins."
          : describeError(cause),
      );
    }
  }
}
