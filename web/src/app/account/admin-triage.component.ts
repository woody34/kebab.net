import {
  Component,
  effect,
  inject,
  output,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiService, describeError } from "../api";
import { relativeWhen } from "../models";
import { SessionStore } from "../session";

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
  imports: [RouterLink],
  template: `
    <div class="list-card" style="margin-top: 20px">
      @for (item of feedback(); track item.id) {
        <article class="list-row" style="align-items: flex-start">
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
                (click)="resolveFeedback(item.id)"
              >
                Resolve
              </button>
              <button
                type="button"
                class="danger-quiet"
                (click)="redact(item.id)"
              >
                Redact
              </button>
            </div>
          }
        </article>
      }
      @if (feedback().length === 0) {
        <p class="empty">No reader feedback yet.</p>
      }
    </div>
    <section style="margin-top: 36px">
      <h2 class="group-label">Article requests</h2>
      <p class="page-lede">
        Zero-result searches where the reader asked for an article. Requesters
        are notified on publish.
      </p>
      <div class="list-card" style="margin-top: 12px">
        @for (item of requests(); track item.id) {
          <article class="list-row" style="align-items: flex-start">
            <div>
              <p>
                <strong>{{ item.title }}</strong>
              </p>
              <p class="page-lede">{{ item.reason }} — {{ item.status }}</p>
            </div>
            @if (!item.redactedAt) {
              <div class="feedback-actions">
                @if (item.status === "queued") {
                  <button
                    type="button"
                    class="primary"
                    (click)="resolveRequest(item.id, 'in_progress')"
                  >
                    Start article
                  </button>
                }
                @if (item.status !== "fulfilled") {
                  <button
                    type="button"
                    class="quiet"
                    (click)="resolveRequest(item.id, 'fulfilled')"
                  >
                    Fulfil
                  </button>
                }
                <button
                  type="button"
                  class="danger-quiet"
                  (click)="redactRequest(item.id)"
                >
                  Redact
                </button>
              </div>
            }
          </article>
        }
        @if (requests().length === 0) {
          <p class="empty">No article requests.</p>
        }
      </div>
    </section>
  `,
})
export class AdminTriageComponent {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  readonly errored = output<string>();
  readonly feedback = signal<FeedbackItem[]>([]);
  readonly requests = signal<ArticleRequest[]>([]);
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
        }
      });
    });
  }

  async redact(id: string): Promise<void> {
    try {
      await this.api.post(`/api/admin/feedback/${id}/redact`);
    } catch (cause) {
      this.errored.emit(describeError(cause));
      return;
    }
    await this.loadAdmin();
  }

  async resolveFeedback(id: string): Promise<void> {
    try {
      await this.api.post(`/api/admin/feedback/${id}/resolve`);
    } catch (cause) {
      this.errored.emit(describeError(cause));
      return;
    }
    await this.loadAdmin();
  }

  async resolveRequest(
    id: string,
    status: "in_progress" | "fulfilled",
  ): Promise<void> {
    try {
      await this.api.post(`/api/admin/article-requests/${id}/resolve`, {
        status,
      });
    } catch (cause) {
      this.errored.emit(describeError(cause));
      return;
    }
    await this.loadAdmin();
  }

  async redactRequest(id: string): Promise<void> {
    try {
      await this.api.post(`/api/admin/article-requests/${id}/redact`);
    } catch (cause) {
      this.errored.emit(describeError(cause));
      return;
    }
    await this.loadAdmin();
  }

  private async loadAdmin(): Promise<void> {
    try {
      this.feedback.set(
        await this.api.get<FeedbackItem[]>("/api/admin/feedback"),
      );
      this.requests.set(
        await this.api.get<ArticleRequest[]>("/api/admin/article-requests"),
      );
    } catch (cause) {
      this.errored.emit(describeError(cause));
    }
  }
}
