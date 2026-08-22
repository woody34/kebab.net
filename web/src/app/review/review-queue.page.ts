import { Component, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiError, ApiService, describeError } from "../api";
import { relativeWhen } from "../models";
import { SessionStore } from "../session";

interface ReviewQueueItem {
  articleId: string;
  slug: string;
  title: string;
  category: string;
  status: string;
  updatedAt?: string | null;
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
    <main class="narrow">
      <div class="queue-head">
        <div>
          <h1 class="page-title">Review queue</h1>
          <p class="page-lede">
            Articles with a revision awaiting review, oldest first.
          </p>
        </div>
        <div class="counts">
          <span class="chip">{{ queue().inReview.length }} in review</span>
          <span class="chip ok">
            {{ queue().awaitingPublish.length }} awaiting publish
          </span>
        </div>
      </div>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      }
      @if (message()) {
        <p class="page-lede">{{ message() }}</p>
      }
      <div class="list-card" style="margin-top: 20px">
        @for (item of queue().inReview; track item.articleId) {
          <a class="list-row" [routerLink]="['/reviews', item.articleId]">
            <span>
              {{ item.title }}
              <span class="meta">
                {{ item.category }}
                @if (item.updatedAt) {
                  · {{ relativeWhen(item.updatedAt) }}
                }
              </span>
            </span>
            <span class="chip">In review</span>
          </a>
        }
        @if (queue().inReview.length === 0) {
          <p class="empty">Nothing in review.</p>
        }
      </div>

      <section style="margin-top: 36px">
        <div class="section-head">
          <div>
            <h2 class="group-label">Approved — awaiting publish</h2>
            <p class="page-lede">
              Reviewed and cleared. Not live until an admin publishes them.
            </p>
          </div>
          @if (session.mayAdmin() && queue().awaitingPublish.length) {
            <button type="button" class="primary" (click)="publishAll()">
              Publish all ({{ queue().awaitingPublish.length }})
            </button>
          }
        </div>
        <div class="list-card" style="margin-top: 12px">
          @for (item of queue().awaitingPublish; track item.articleId) {
            <a class="list-row" [routerLink]="['/reviews', item.articleId]">
              <span>
                {{ item.title }}
                <span class="meta">{{ item.category }}</span>
              </span>
              <span class="chip ok">Approved</span>
            </a>
          }
          @if (queue().awaitingPublish.length === 0) {
            <p class="empty">No approved drafts waiting to publish.</p>
          }
        </div>
      </section>

      <section style="margin-top: 36px">
        <h2 class="group-label">Needs re-verification</h2>
        <p class="page-lede">
          Published articles whose automated check is failing, or whose review
          is overdue.
        </p>
        <div class="list-card" style="margin-top: 12px">
          @for (item of queue().needsReverification; track item.articleId) {
            <a class="list-row" [routerLink]="['/reviews', item.articleId]">
              <span>
                {{ item.title }}
                <span class="meta">{{ item.category }}</span>
              </span>
              <span class="chip warn">Needs re-verification</span>
            </a>
          }
          @if (queue().needsReverification.length === 0) {
            <p class="empty">Every published article is current.</p>
          }
        </div>
      </section>
    </main>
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
  readonly relativeWhen = relativeWhen;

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
