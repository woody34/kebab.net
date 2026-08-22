import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ArticleBodyComponent } from '../markdown/article-body.component';
import { SessionStore } from '../session';

interface ReviewDetail {
  article: { id: string; slug: string; title: string; category: string };
  publishedBody?: string | null;
  proposedBody?: string | null;
  review?: {
    state: string;
    headRevisionId: string;
    assignees: string[];
    verdicts: { kind: string; actor: string; comment?: string | null; createdAt: string }[];
    merge: {
      approvals: string[];
      changesRequested: string[];
      approvalsRemaining: number;
      unmetReasons: string[];
      overrideRequired: boolean;
    };
  } | null;
  audit: { event: string; createdAt: string; createdByName?: string | null; overrideReasons: string[] }[];
}

@Component({
  selector: 'kb-review-detail',
  standalone: true,
  imports: [CommonModule, RouterLink, ArticleBodyComponent],
  template: `
    <section class="page">
      <p><a routerLink="/reviews">← Review queue</a></p>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (detail()) {
        <header class="page-head">
          <div>
            <h1>{{ detail()!.article.title }}</h1>
            <p class="lede">{{ detail()!.review?.state ?? 'No open review' }} · {{ detail()!.article.slug }}</p>
          </div>
          <div class="row">
            <button type="button" (click)="verdict('Approve')">Approve</button>
            <button type="button" class="ghost" (click)="verdict('RequestChanges')">Request changes</button>
            <button type="button" class="ghost" (click)="drive('reject')">Deny</button>
            @if (session.mayAdmin()) {
              <button type="button" (click)="drive('publish')">Publish</button>
              <button type="button" class="ghost" (click)="drive('archive')">Archive</button>
            }
          </div>
        </header>
        @if (detail()!.review?.merge; as merge) {
          <p>
            {{ merge.approvalsRemaining }} approval(s) remaining
            @if (merge.overrideRequired) {
              · merge gate blocked
            }
          </p>
          @if (merge.unmetReasons.length) {
            <ul>
              @for (reason of merge.unmetReasons; track reason) {
                <li>{{ reason }}</li>
              }
            </ul>
          }
        }
        @if (detail()!.review?.assignees?.length) {
          <p>Assignees: {{ detail()!.review!.assignees.join(', ') }}</p>
        }
        <div class="split">
          <section>
            <h2>Proposed</h2>
            @if (detail()!.proposedBody) {
              <kb-article-body [markdown]="detail()!.proposedBody!" />
            } @else {
              <p>No proposed revision.</p>
            }
          </section>
          <section>
            <h2>Published</h2>
            @if (detail()!.publishedBody) {
              <kb-article-body [markdown]="detail()!.publishedBody!" />
            } @else {
              <p>No published revision yet.</p>
            }
          </section>
        </div>
        <section class="card">
          <h2>Audit timeline</h2>
          <ul>
            @for (entry of detail()!.audit; track entry.createdAt + entry.event) {
              <li>{{ entry.event }} · {{ entry.createdByName || 'pipeline' }} · {{ entry.createdAt }}</li>
            }
          </ul>
        </section>
      }
    </section>
  `,
  styles: [
    `
      .split {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 1rem;
      }
      @media (max-width: 900px) {
        .split {
          grid-template-columns: 1fr;
        }
      }
    `,
  ],
})
export class ReviewDetailPage {
  private readonly route = inject(ActivatedRoute);
  readonly session = inject(SessionStore);
  readonly detail = signal<ReviewDetail | null>(null);
  readonly error = signal<string | null>(null);

  constructor() {
    void this.load();
  }

  async verdict(kind: 'Approve' | 'RequestChanges'): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get('articleId');
    const response = await fetch(`/api/reviews/${articleId}/verdicts`, {
      method: 'POST',
      headers: this.session.headers(),
      body: JSON.stringify({ kind }),
    });
    if (!response.ok) {
      this.error.set('That verdict was rejected.');
      return;
    }
    if (kind === 'Approve') {
      await this.drive('approve');
      return;
    }
    await this.drive('reject');
  }

  async drive(action: 'approve' | 'reject' | 'publish' | 'archive'): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get('articleId');
    const body =
      action === 'approve'
        ? JSON.stringify({ revisionId: this.detail()?.review?.headRevisionId })
        : '{}';
    const response = await fetch(`/api/articles/${articleId}/${action}`, {
      method: 'POST',
      headers: this.session.headers(),
      body,
    });
    if (!response.ok) {
      this.error.set('That action was rejected.');
      return;
    }
    await this.load();
  }

  private async load(): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get('articleId');
    const response = await fetch(`/api/reviews/${articleId}`, { headers: this.session.headers() });
    if (!response.ok) {
      this.error.set('Could not load this review.');
      return;
    }
    this.detail.set(await response.json());
  }
}
