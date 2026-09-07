import { Service, inject, signal } from "@angular/core";
import {
  ApiError,
  ApiService,
  describeError,
  toastFailure,
} from "../api.service";
import { ArticlesStore } from "../articles.service";
import { DataCache } from "../data-cache.service";
import { ReviewDetail, ReviewQueue, ReviewQueueItem } from "../models";
import { Latest } from "../shared/latest";
import { ToastStore } from "../shared/toast.service";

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
 * too. Successes and failures are reported through toasts here, so pages
 * only track which button is busy.
 */
@Service()
export class ReviewsStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly articles = inject(ArticlesStore);
  private readonly reviews = inject(DataCache).scope("reviews");
  private readonly kb = inject(DataCache).scope("kb");
  private readonly latestDetail = new Latest();

  readonly queue = signal<ReviewQueue>(EMPTY_QUEUE);
  readonly queueError = signal<string | null>(null);
  readonly queueLoading = signal(true);

  readonly detail = signal<ReviewDetail | null>(null);
  readonly detailError = signal<string | null>(null);
  readonly detailLoading = signal(true);

  async loadQueue(options?: { quiet?: boolean }): Promise<void> {
    const { error } = await this.reviews.load<ReviewQueue>(
      "/api/reviews",
      (queue) => {
        this.queue.set(queue);
        this.queueError.set(null);
      },
      { loading: this.queueLoading, quiet: options?.quiet },
    );
    if (error) {
      this.queueError.set(
        error instanceof ApiError &&
          (error.status === 401 || error.status === 403)
          ? "Review queue is restricted to reviewers and admins."
          : describeError(error),
      );
    }
  }

  /** Switch to (or refresh) one review; a newer call supersedes this one. */
  async loadDetail(
    articleId: string,
    options?: { quiet?: boolean },
  ): Promise<void> {
    if (!options?.quiet) {
      this.detail.set(null);
      this.detailError.set(null);
    }
    const outcome = await this.reviews.load<ReviewDetail>(
      `/api/reviews/${encodeURIComponent(articleId)}`,
      (detail) => {
        this.detail.set(detail);
        this.detailError.set(null);
      },
      {
        loading: this.detailLoading,
        quiet: options?.quiet,
        current: this.latestDetail.begin(),
      },
    );
    if (outcome.error && !outcome.painted) {
      this.detailError.set(describeError(outcome.error));
    }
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
    await this.loadDetail(articleId, { quiet: true });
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
    if (action === "publish") {
      await this.articles.refresh();
    }
    await this.loadDetail(articleId, { quiet: true });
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
    await this.articles.refresh();
    await this.loadQueue({ quiet: true });
  }
}

const DRIVE_DONE: Record<DriveAction, string> = {
  approve: "Revision approved.",
  reject: "Revision denied.",
  publish: "Article published.",
  archive: "Article archived.",
};
