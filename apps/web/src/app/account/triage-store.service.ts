import { Service, effect, inject, signal, untracked } from "@angular/core";
import { ApiService, describeError, toastFailure } from "../api.service";
import { DataCache } from "../data-cache.service";
import { ArticleRequest, FeedbackItem } from "../models";
import { SessionStore } from "../session.service";
import { Latest } from "../shared/latest";
import { ToastStore } from "../shared/toast.service";

export type RequestResolution = "in_progress" | "fulfilled";

/**
 * Admin triage: reader feedback and article requests, and what an admin
 * does with them. Loads reactively from mayAdmin() so an admin hard-
 * refreshing the page gets the lists as soon as /api/me resolves.
 */
@Service()
export class TriageStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly admin = inject(DataCache).scope("admin");
  private readonly latest = new Latest();

  readonly feedback = signal<FeedbackItem[]>([]);
  readonly requests = signal<ArticleRequest[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      const admin = this.session.mayAdmin();
      this.admin.version();
      untracked(() => {
        if (admin) {
          void this.load();
        } else {
          this.feedback.set([]);
          this.requests.set([]);
          this.error.set(null);
          this.loading.set(false);
        }
      });
    });
  }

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
    // Invalidating bumps the cache version, which re-runs the load effect.
    this.admin.invalidate();
    return true;
  }

  private async load(): Promise<void> {
    const current = this.latest.begin();
    // One loading flag covers both lists, so neither load owns it: it is
    // raised only when nothing is cached to paint meanwhile.
    const painted = ["/api/admin/feedback", "/api/admin/article-requests"].some(
      (path) => this.admin.peek(path),
    );
    if (
      !painted &&
      this.feedback().length === 0 &&
      this.requests().length === 0
    ) {
      this.loading.set(true);
    }
    const shared = { quiet: true, current };
    const [feedback, requests] = await Promise.all([
      this.admin.load<FeedbackItem[]>(
        "/api/admin/feedback",
        (items) => this.feedback.set(items),
        shared,
      ),
      this.admin.load<ArticleRequest[]>(
        "/api/admin/article-requests",
        (items) => this.requests.set(items),
        shared,
      ),
    ]);
    if (!current()) {
      return;
    }
    this.loading.set(false);
    const error = feedback.error ?? requests.error;
    this.error.set(error ? describeError(error) : null);
  }
}
