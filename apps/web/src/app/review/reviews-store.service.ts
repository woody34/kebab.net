import { Service, computed, inject, signal } from "@angular/core";
import {
  ApiError,
  ApiService,
  describeError,
  toastFailure,
} from "../api.service";
import { DataCache } from "../data-cache.service";
import { ReviewDetail, ReviewQueue, ReviewQueueItem } from "../models";
import { SessionStore } from "../session.service";
import { ToastStore } from "../shared/toast.service";
import { cachedResource, firstLoad, valueOr } from "../shared/cached-resource";

export type VerdictKind = "Approve" | "RequestChanges" | "Comment";
export type DriveAction = "approve" | "reject" | "publish" | "archive";

const EMPTY_QUEUE: ReviewQueue = {
  inReview: [],
  awaitingPublish: [],
  needsReverification: [],
};

/**
 * The review queue and the review being looked at, with every decision a
 * reviewer or admin can make about them. Owns the cache policy: a verdict
 * or assignment changes only reviews, while approve / reject / publish /
 * archive can change what readers see, so those drop the knowledge base
 * too. Invalidating the reviews scope re-reads both the queue and the
 * selected review, so no action needs to ask for a refresh. Successes and
 * failures are reported through toasts here, so pages only track which
 * button is busy.
 */
@Service()
export class ReviewsStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly reviews = inject(DataCache).scope("reviews");
  private readonly kb = inject(DataCache).scope("kb");

  /** Which review the detail page is showing, or null for none. */
  private readonly selected = signal<string | null>(null);

  private readonly waiting = cachedResource(
    this.reviews,
    () => (this.session.identity() ? "/api/reviews" : undefined),
    EMPTY_QUEUE,
  );
  private readonly review = cachedResource<ReviewDetail | null>(
    this.reviews,
    () => {
      const articleId = this.selected();
      return articleId
        ? `/api/reviews/${encodeURIComponent(articleId)}`
        : undefined;
    },
    null,
  );

  readonly queue = valueOr(this.waiting, EMPTY_QUEUE);
  readonly queueLoading = firstLoad(this.waiting);
  readonly queueError = computed(() => restricted(this.waiting.error()));

  readonly detail = valueOr(this.review, null);
  readonly detailLoading = firstLoad(this.review);
  readonly detailError = computed(() => {
    const failed = this.review.error();
    return failed ? describeError(failed) : null;
  });

  /** Point the detail signals at one review; null clears them. */
  select(articleId: string | null): void {
    this.selected.set(articleId);
  }

  async saveAssignees(articleId: string, uids: string[]): Promise<boolean> {
    try {
      await this.api.put(`/api/reviews/${articleId}/assignees`, { uids });
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    this.reviews.invalidate();
    this.toasts.success("Assignees saved.");
    return true;
  }

  /** Record a verdict; the caller decides what follows (approve drives too). */
  async castVerdict(
    articleId: string,
    kind: VerdictKind,
    comment: string | null,
  ): Promise<boolean> {
    try {
      await this.api.post(`/api/reviews/${articleId}/verdicts`, {
        kind,
        comment,
      });
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    this.reviews.invalidate();
    return true;
  }

  /** Move the article through its lifecycle; each step can change what readers see. */
  async drive(articleId: string, action: DriveAction): Promise<boolean> {
    const body =
      action === "approve"
        ? { revisionId: this.detail()?.review?.headRevisionId }
        : {};
    try {
      await this.api.post(`/api/articles/${articleId}/${action}`, body);
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    this.reviews.invalidate();
    this.kb.invalidate();
    this.toasts.success(DRIVE_DONE[action]);
    return true;
  }

  /** Publish every approved draft at once and report the tally. */
  async publishAll(items: readonly ReviewQueueItem[]): Promise<void> {
    const results = await Promise.allSettled(
      items.map((item) =>
        this.api.post(`/api/articles/${item.articleId}/publish`),
      ),
    );
    const published = results.filter((r) => r.status === "fulfilled").length;
    const failed = results.length - published;
    const noun = published === 1 ? "article" : "articles";
    if (failed === 0) {
      this.toasts.success(`Published ${published} ${noun}.`);
    } else {
      this.toasts.error(`Published ${published} ${noun}; ${failed} failed.`);
    }
    this.reviews.invalidate();
    this.kb.invalidate();
  }
}

/** A reader who reached the queue gets told why it is empty, not an HTTP code. */
function restricted(failed: Error | undefined): string | null {
  if (!failed) {
    return null;
  }
  return failed instanceof ApiError &&
    (failed.status === 401 || failed.status === 403)
    ? "Review queue is restricted to reviewers and admins."
    : describeError(failed);
}

const DRIVE_DONE: Record<DriveAction, string> = {
  approve: "Revision approved.",
  reject: "Revision denied.",
  publish: "Article published.",
  archive: "Article archived.",
};
