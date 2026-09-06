import { Component, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiError, ApiService, describeError } from "../api";
import { queueAge } from "../models";
import { ArticlesStore } from "../articles";
import { SessionStore } from "../session";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TenantStore } from "../tenant";
import { DataCache } from "../data-cache";

interface ReviewQueueItem {
  articleId: string;
  slug: string;
  title: string;
  category: string;
  status: string;
  updatedAt?: string | null;
  noteCount?: number;
  version?: string | null;
  staleReason?: string | null;
}

interface ReviewQueue {
  inReview: ReviewQueueItem[];
  awaitingPublish: ReviewQueueItem[];
  needsReverification: ReviewQueueItem[];
}

@Component({
  selector: "kb-review-queue",
  imports: [RouterLink, StatusBlockComponent],
  template: `
    <main id="kb-main" class="narrow">
      <div class="page-head">
        <div>
          <h1 class="review-page-title">{{ tenant.copy().reviewTitle }}</h1>
          <p class="page-lede">
            {{ tenant.copy().reviewLede }}
          </p>
        </div>
        <div class="counts">
          @if (loading()) {
            <span class="chip">Loading queue…</span>
          } @else {
            <span class="chip">{{ queue().inReview.length }} in review</span>
            <span class="chip ok">
              {{ queue().awaitingPublish.length }} awaiting publish
            </span>
          }
        </div>
      </div>
      @if (error()) {
        <p class="notice" role="alert">{{ error() }}</p>
      }
      @if (message()) {
        <p class="page-lede">{{ message() }}</p>
      }
      @if (loading()) {
        <kb-status
          kind="loading"
          layout="list"
          title="Loading the review queue"
        />
      } @else if (!error()) {
        <div class="list-card glass">
          @for (item of queue().inReview; track item.articleId) {
            <a
              class="list-row queue-row"
              [routerLink]="['/reviews', item.articleId]"
            >
              <span>
                <span class="queue-title">{{ item.title }}</span>
                <span class="meta">{{ meta(item, "submitted") }}</span>
              </span>
              <span class="row-end">
                @if (item.noteCount) {
                  <span class="note-count">{{ notes(item.noteCount) }}</span>
                }
                <span class="chip">In review</span>
                <svg
                  class="chevron"
                  aria-hidden="true"
                  width="16"
                  height="16"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.4"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M9 6l6 6-6 6" />
                </svg>
              </span>
            </a>
          }
          @if (queue().inReview.length === 0) {
            <kb-status
              kind="empty"
              layout="list"
              title="Queue is clear"
              lede="New proposals land here when a capture is ingested and needs a verdict."
            />
          }
        </div>

        <section class="queue-section">
          <div class="section-head">
            <div>
              <h2 class="group-label">Approved — awaiting publish</h2>
              <p class="page-lede">
                Reviewed and cleared. Not live until an admin publishes them.
              </p>
            </div>
            @if (session.mayAdmin() && queue().awaitingPublish.length) {
              <button
                type="button"
                class="primary"
                [disabled]="busy() !== null"
                (click)="publishAll()"
              >
                {{
                  busy() === "publish-all"
                    ? "Publishing…"
                    : "Publish all (" + queue().awaitingPublish.length + ")"
                }}
              </button>
            }
          </div>
          <div class="list-card glass flat">
            @for (item of queue().awaitingPublish; track item.articleId) {
              <a
                class="list-row queue-row"
                [routerLink]="['/reviews', item.articleId]"
              >
                <span>
                  <span class="queue-title">{{ item.title }}</span>
                  <span class="meta">{{ meta(item, "approved") }}</span>
                </span>
                <span class="row-end">
                  @if (item.noteCount) {
                    <span class="note-count">{{ notes(item.noteCount) }}</span>
                  }
                  <span class="chip ok">Approved</span>
                </span>
              </a>
            }
            @if (queue().awaitingPublish.length === 0) {
              <kb-status
                kind="empty"
                layout="list"
                title="Nothing waiting to publish"
                lede="Approved drafts appear here until an admin publishes them."
              />
            }
          </div>
        </section>

        <section class="queue-section">
          <div class="section-head">
            <div>
              <h2 class="group-label">Needs re-verification</h2>
              <p class="page-lede">
                Published articles whose automated check is failing or skipped,
                or whose review is overdue.
              </p>
            </div>
          </div>
          <div class="list-card glass flat">
            @for (item of queue().needsReverification; track item.articleId) {
              <a
                class="list-row queue-row"
                [routerLink]="['/reviews', item.articleId]"
              >
                <span>
                  <span class="queue-title">{{ item.title }}</span>
                  <span class="meta">{{ publishedMeta(item) }}</span>
                </span>
                <span class="row-end">
                  <span class="chip warn">{{
                    item.staleReason || "Needs re-verification"
                  }}</span>
                </span>
              </a>
            }
            @if (queue().needsReverification.length === 0) {
              <kb-status
                kind="empty"
                layout="list"
                title="Published articles are current"
                lede="This list fills when an automated check fails or a review is overdue."
              />
            }
          </div>
        </section>
      }
    </main>
  `,
})
export class ReviewQueuePage {
  readonly tenant = inject(TenantStore);
  readonly session = inject(SessionStore);
  private readonly api = inject(ApiService);
  private readonly articles = inject(ArticlesStore);
  private readonly reviews = inject(DataCache).scope("reviews");
  readonly queue = signal<ReviewQueue>({
    inReview: [],
    awaitingPublish: [],
    needsReverification: [],
  });
  readonly error = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly loading = signal(true);
  readonly busy = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  meta(item: ReviewQueueItem, verb: "submitted" | "approved"): string {
    const age = queueAge(item.updatedAt);
    return age ? `${item.category} · ${verb} ${age}` : item.category;
  }

  publishedMeta(item: ReviewQueueItem): string {
    return item.version
      ? `${item.category} · published v${item.version}`
      : item.category;
  }

  notes(count: number): string {
    return count === 1 ? "1 note" : `${count} notes`;
  }

  async publishAll(): Promise<void> {
    await runExclusive(this.busy, "publish-all", async () => {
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
      this.reviews.invalidate();
      await this.articles.refresh();
      await this.load({ quiet: true });
    });
  }

  private async load(options?: { quiet?: boolean }): Promise<void> {
    const cached = this.reviews.peek<ReviewQueue>("/api/reviews");
    if (cached) {
      // Paint the last known queue at once; refresh behind it if stale.
      this.queue.set(cached.value);
      this.error.set(null);
      this.loading.set(false);
      if (cached.fresh) {
        return;
      }
    } else if (!options?.quiet) {
      this.loading.set(true);
    }
    try {
      this.queue.set(await this.reviews.get<ReviewQueue>("/api/reviews"));
      this.error.set(null);
    } catch (cause) {
      this.error.set(
        cause instanceof ApiError &&
          (cause.status === 401 || cause.status === 403)
          ? "Review queue is restricted to reviewers and admins."
          : describeError(cause),
      );
    } finally {
      this.loading.set(false);
    }
  }
}
