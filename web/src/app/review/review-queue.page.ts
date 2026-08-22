import { CommonModule } from "@angular/common";
import { Component, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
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
  standalone: true,
  imports: [CommonModule, RouterLink],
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
    </section>
  `,
})
export class ReviewQueuePage {
  readonly session = inject(SessionStore);
  readonly queue = signal<ReviewQueue>({
    inReview: [],
    awaitingPublish: [],
    needsReverification: [],
  });
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  groups(): { title: string; items: ReviewQueueItem[] }[] {
    const queue = this.queue();
    return [
      { title: "In review", items: queue.inReview },
      { title: "Approved awaiting publish", items: queue.awaitingPublish },
      { title: "Needs re-verification", items: queue.needsReverification },
    ];
  }

  async publishAll(): Promise<void> {
    let published = 0;
    for (const item of this.queue().awaitingPublish) {
      const response = await fetch(`/api/articles/${item.articleId}/publish`, {
        method: "POST",
        headers: this.session.headers(),
      });
      if (response.ok) published += 1;
    }
    this.message.set(`Published ${published} article(s).`);
    await this.load();
  }

  private async load(): Promise<void> {
    const response = await fetch("/api/reviews", {
      headers: this.session.headers(),
    });
    if (!response.ok) {
      this.error.set("Review queue is restricted to reviewers and admins.");
      return;
    }
    this.queue.set(await response.json());
  }
}
