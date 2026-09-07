import { Component, inject, signal } from "@angular/core";
import { Router, RouterLink } from "@angular/router";
import { AgentAccess } from "../agent/agent-access.service";
import { reviewQueueTools } from "../agent/review-tools";
import { ReviewQueueItem, queueAge } from "../models";
import { SessionStore } from "../session.service";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TenantStore } from "../tenant.service";
import { ReviewsStore } from "./reviews-store.service";
import { IconComponent } from "../shared/icon.component";
import { BusyButtonComponent } from "../shared/busy-button.component";

@Component({
  selector: "kb-review-queue",
  imports: [
    RouterLink,
    StatusBlockComponent,
    IconComponent,
    BusyButtonComponent,
  ],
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
      @if (error(); as message) {
        <kb-status kind="error" [title]="message" />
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
                <kb-icon class="chevron" name="chevron" />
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
              <h2 class="group-label">Approved, awaiting publish</h2>
              <p class="page-lede">
                Reviewed and cleared. Not live until an admin publishes them.
              </p>
            </div>
            @if (session.mayAdmin() && queue().awaitingPublish.length) {
              <button
                kbBusyButton
                type="button"
                class="primary"
                key="publish-all"
                [busy]="busy()"
                [idle]="'Publish all (' + queue().awaitingPublish.length + ')'"
                active="Publishing…"
                (click)="publishAll()"
              ></button>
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
  private readonly reviews = inject(ReviewsStore);
  readonly queue = this.reviews.queue;
  readonly error = this.reviews.queueError;
  readonly loading = this.reviews.queueLoading;
  readonly busy = signal<string | null>(null);

  constructor() {
    const access = inject(AgentAccess);
    access.expose(reviewQueueTools(this, access, inject(Router)));
    access.describePage(() => {
      const queue = this.queue();
      return {
        kind: "review-queue",
        inReview: queue.inReview.length,
        awaitingPublish: queue.awaitingPublish.length,
        needsReverification: queue.needsReverification.length,
      };
    });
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

  publishAll(): Promise<void> {
    return runExclusive(this.busy, "publish-all", () =>
      this.reviews.publishAll(this.queue().awaitingPublish),
    );
  }
}
