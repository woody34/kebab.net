import { Service, inject } from "@angular/core";
import { ApiService, toastFailure } from "../api.service";
import { DataCache } from "../data-cache.service";
import { ArticleRequest, FeedbackItem } from "../models";
import { SessionStore } from "../session.service";
import { ToastStore } from "../shared/toast.service";
import {
  cachedResource,
  errorText,
  firstLoad,
  valueOr,
} from "../shared/cached-resource";

export type RequestResolution = "in_progress" | "fulfilled";

const NO_FEEDBACK: FeedbackItem[] = [];
const NO_REQUESTS: ArticleRequest[] = [];

/**
 * Admin triage: reader feedback and article requests, and what an admin
 * does with them. Both lists key off mayAdmin(), so an admin hard-refreshing
 * the page gets them as soon as /api/me resolves.
 */
@Service()
export class TriageStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly admin = inject(DataCache).scope("admin");

  private readonly reported = cachedResource(
    this.admin,
    () => (this.session.mayAdmin() ? "/api/admin/feedback" : undefined),
    NO_FEEDBACK,
  );
  private readonly asked = cachedResource(
    this.admin,
    () => (this.session.mayAdmin() ? "/api/admin/article-requests" : undefined),
    NO_REQUESTS,
  );

  readonly feedback = valueOr(this.reported, NO_FEEDBACK);
  readonly requests = valueOr(this.asked, NO_REQUESTS);
  readonly loading = firstLoad(this.reported, this.asked);
  readonly error = errorText(this.reported, this.asked);

  redactFeedback(id: string): Promise<boolean> {
    return this.act(
      `/api/admin/feedback/${id}/redact`,
      {},
      "Feedback redacted.",
    );
  }

  resolveFeedback(id: string): Promise<boolean> {
    return this.act(
      `/api/admin/feedback/${id}/resolve`,
      {},
      "Feedback resolved.",
    );
  }

  resolveRequest(id: string, status: RequestResolution): Promise<boolean> {
    return this.act(
      `/api/admin/article-requests/${id}/resolve`,
      { status },
      status === "in_progress" ? "Article started." : "Request fulfilled.",
    );
  }

  redactRequest(id: string): Promise<boolean> {
    return this.act(
      `/api/admin/article-requests/${id}/redact`,
      {},
      "Request redacted.",
    );
  }

  /** One admin action: post, report, and re-read the lists behind the page. */
  private async act(
    path: string,
    body: unknown,
    done: string,
  ): Promise<boolean> {
    try {
      await this.api.post(path, body);
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    this.toasts.success(done);
    // Invalidating bumps the scope's version, which reloads both lists
    // behind the rows already on screen.
    this.admin.invalidate();
    return true;
  }
}
