import {
  Component,
  effect,
  inject,
  output,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, describeError } from "../api";
import { SessionStore } from "../session";

interface FeedbackItem {
  id: string;
  articleSlug: string;
  body: string;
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
  template: `
    <section class="card">
      <h2>Feedback triage</h2>
      @for (item of feedback(); track item.id) {
        <article class="row">
          <div>
            <strong>{{ item.articleSlug }}</strong>
            <p>{{ item.body }}</p>
          </div>
          @if (!item.redactedAt && !item.resolvedAt) {
            <button
              type="button"
              class="ghost"
              (click)="resolveFeedback(item.id)"
            >
              Resolve
            </button>
            <button type="button" class="ghost" (click)="redact(item.id)">
              Redact
            </button>
          }
        </article>
      }
    </section>
    <section class="card">
      <h2>Article requests</h2>
      @for (item of requests(); track item.id) {
        <article class="row">
          <div>
            <strong>{{ item.title }}</strong>
            <p>{{ item.reason }} — {{ item.status }}</p>
          </div>
          @if (!item.redactedAt) {
            @if (item.status === "queued") {
              <button
                type="button"
                class="ghost"
                (click)="resolveRequest(item.id, 'in_progress')"
              >
                Start
              </button>
            }
            @if (item.status !== "fulfilled") {
              <button
                type="button"
                class="ghost"
                (click)="resolveRequest(item.id, 'fulfilled')"
              >
                Fulfil
              </button>
            }
            <button
              type="button"
              class="ghost"
              (click)="redactRequest(item.id)"
            >
              Redact
            </button>
          }
        </article>
      }
    </section>
  `,
})
export class AdminTriageComponent {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  readonly errored = output<string>();
  readonly feedback = signal<FeedbackItem[]>([]);
  readonly requests = signal<ArticleRequest[]>([]);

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
