import {
  Component,
  effect,
  inject,
  output,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiService, describeError, toastFailure } from "../api";
import { relativeWhen } from "../models";
import { SessionStore } from "../session";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { ToastStore } from "../shared/toast";
import { DataCache } from "../data-cache";

interface FeedbackItem {
  id: string;
  articleSlug: string;
  body: string;
  createdAt?: string | null;
  redactedAt?: string | null;
  resolvedAt?: string | null;
}

interface ArticleRequest {
  id: string;
  title: string;
  reason: string;
  status: string;
  redactedAt?: string | null;
}

/**
 * Admin-only triage surface: feedback and article-request queues. Loading is
 * driven reactively from mayAdmin() so an admin hard-refreshing the page gets
 * the lists as soon as /api/me resolves; failures bubble to the host page's
 * error banner via the errored output.
 */
@Component({
  selector: "kb-admin-triage",
  imports: [RouterLink, StatusBlockComponent],
  template: `
    <div class="list-card glass">
      @if (loading()) {
        <kb-status kind="loading" title="Loading reader feedback" />
      } @else if (feedback().length === 0) {
        <kb-status
          kind="empty"
          layout="list"
          title="No reader notes"
          lede="Private comments from article pages land here for triage. Redact anything that contains patient information."
        />
      } @else {
        @for (item of feedback(); track item.id) {
          <article class="list-row triage-row">
            <div>
              <p class="quote">{{ item.body }}</p>
              <p class="page-lede">
                <a [routerLink]="['/articles', item.articleSlug]">{{
                  item.articleSlug
                }}</a>
                @if (item.createdAt) {
                  · {{ relativeWhen(item.createdAt) }}
                }
                @if (item.resolvedAt) {
                  · resolved
                }
                @if (item.redactedAt) {
                  · redacted
                }
              </p>
            </div>
            @if (!item.redactedAt && !item.resolvedAt) {
              <div class="feedback-actions">
                <button
                  type="button"
                  class="quiet"
                  [disabled]="busy() !== null"
                  (click)="resolveFeedback(item.id)"
                >
                  {{
                    busy() === item.id + ":resolve" ? "Resolving…" : "Resolve"
                  }}
                </button>
                <button
                  type="button"
                  class="danger-quiet"
                  [disabled]="busy() !== null"
                  (click)="redact(item.id)"
                >
                  {{ busy() === item.id + ":redact" ? "Redacting…" : "Redact" }}
                </button>
              </div>
            }
          </article>
        }
      }
    </div>
    <section class="queue-section">
      <div class="section-head">
        <div>
          <h2 class="group-label">Article requests</h2>
          <p class="page-lede">
            Zero-result searches where the reader asked for an article.
            Requesters are notified on publish.
          </p>
        </div>
      </div>
      <div class="list-card glass">
        @if (loading()) {
          <kb-status kind="loading" title="Loading article requests" />
        } @else if (requests().length === 0) {
          <kb-status
            kind="empty"
            layout="list"
            title="No article requests"
            lede="Readers can request a topic when search finds nothing."
          />
        } @else {
          @for (item of requests(); track item.id) {
            <article class="list-row triage-row">
              <div>
                <p class="quote">{{ item.title }}</p>
                <p class="page-lede">“{{ item.reason }}” — {{ item.status }}</p>
              </div>
              @if (!item.redactedAt) {
                <div class="feedback-actions">
                  @if (item.status === "queued") {
                    <button
                      type="button"
                      class="primary"
                      [disabled]="busy() !== null"
                      (click)="resolveRequest(item.id, 'in_progress')"
                    >
                      {{
                        busy() === item.id + ":start"
                          ? "Starting…"
                          : "Start article"
                      }}
                    </button>
                  }
                  @if (item.status !== "fulfilled") {
                    <button
                      type="button"
                      class="quiet"
                      [disabled]="busy() !== null"
                      (click)="resolveRequest(item.id, 'fulfilled')"
                    >
                      {{
                        busy() === item.id + ":fulfil" ? "Updating…" : "Fulfil"
                      }}
                    </button>
                  }
                  <button
                    type="button"
                    class="danger-quiet"
                    [disabled]="busy() !== null"
                    (click)="redactRequest(item.id)"
                  >
                    {{
                      busy() === item.id + ":redact-request"
                        ? "Redacting…"
                        : "Redact"
                    }}
                  </button>
                </div>
              }
            </article>
          }
        }
      </div>
    </section>
  `,
})
export class AdminTriageComponent {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly toasts = inject(ToastStore);
  private readonly admin = inject(DataCache).scope("admin");
  readonly errored = output<string>();
  readonly feedback = signal<FeedbackItem[]>([]);
  readonly requests = signal<ArticleRequest[]>([]);
  readonly loading = signal(true);
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  constructor() {
    effect(() => {
      const admin = this.session.mayAdmin();
      untracked(() => {
        if (admin) {
          void this.loadAdmin();
        } else {
          this.feedback.set([]);
          this.requests.set([]);
          this.loading.set(false);
        }
      });
    });
  }

  async redact(id: string): Promise<void> {
    await runExclusive(this.busy, `${id}:redact`, async () => {
      try {
        await this.api.post(`/api/admin/feedback/${id}/redact`);
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.admin.invalidate();
      this.toasts.success("Feedback redacted.");
      await this.loadAdmin({ quiet: true });
    });
  }

  async resolveFeedback(id: string): Promise<void> {
    await runExclusive(this.busy, `${id}:resolve`, async () => {
      try {
        await this.api.post(`/api/admin/feedback/${id}/resolve`);
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.admin.invalidate();
      this.toasts.success("Feedback resolved.");
      await this.loadAdmin({ quiet: true });
    });
  }

  async resolveRequest(
    id: string,
    status: "in_progress" | "fulfilled",
  ): Promise<void> {
    const key = status === "in_progress" ? `${id}:start` : `${id}:fulfil`;
    await runExclusive(this.busy, key, async () => {
      try {
        await this.api.post(`/api/admin/article-requests/${id}/resolve`, {
          status,
        });
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.admin.invalidate();
      this.toasts.success(
        status === "in_progress" ? "Article started." : "Request fulfilled.",
      );
      await this.loadAdmin({ quiet: true });
    });
  }

  async redactRequest(id: string): Promise<void> {
    await runExclusive(this.busy, `${id}:redact-request`, async () => {
      try {
        await this.api.post(`/api/admin/article-requests/${id}/redact`);
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.admin.invalidate();
      this.toasts.success("Request redacted.");
      await this.loadAdmin({ quiet: true });
    });
  }

  private async loadAdmin(options?: { quiet?: boolean }): Promise<void> {
    const feedback = this.admin.peek<FeedbackItem[]>("/api/admin/feedback");
    const requests = this.admin.peek<ArticleRequest[]>(
      "/api/admin/article-requests",
    );
    if (feedback && requests) {
      this.feedback.set(feedback.value);
      this.requests.set(requests.value);
      this.loading.set(false);
      if (feedback.fresh && requests.fresh) {
        return;
      }
    } else if (!options?.quiet) {
      this.loading.set(true);
    }
    try {
      const [fresh, freshRequests] = await Promise.all([
        this.admin.get<FeedbackItem[]>("/api/admin/feedback"),
        this.admin.get<ArticleRequest[]>("/api/admin/article-requests"),
      ]);
      this.feedback.set(fresh);
      this.requests.set(freshRequests);
    } catch (cause) {
      this.errored.emit(describeError(cause));
    } finally {
      this.loading.set(false);
    }
  }
}
