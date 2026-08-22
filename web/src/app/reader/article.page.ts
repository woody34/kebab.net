import { CommonModule } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ArticleBodyComponent } from '../markdown/article-body.component';
import { SessionStore } from '../session';
import { TenantStore } from '../tenant';

interface PublishedArticle {
  articleId: string;
  slug: string;
  title: string;
  category: string;
  body: string;
  version?: string | null;
  publishedAt?: string | null;
  tags: string[];
  stale: boolean;
  verification?: { outcome: string } | null;
  releaseChanges?: { previousVersion?: string | null; currentVersion?: string | null; changedSections: string[] } | null;
  versionHistory: { version?: string | null; publishedAt: string; current: boolean }[];
}

@Component({
  selector: 'kb-article',
  standalone: true,
  imports: [CommonModule, RouterLink, ArticleBodyComponent],
  template: `
    <article class="page article">
      @if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (detail()) {
        <p><a routerLink="/">← Knowledge base</a></p>
        <header>
          <div class="chips">
            <span class="chip">{{ documentId() }}</span>
            <span class="chip">{{ detail()!.category }}</span>
            @if (detail()!.version) {
              <span class="chip">v{{ detail()!.version }}</span>
            }
            @if (detail()!.publishedAt) {
              <span class="chip">Reviewed {{ detail()!.publishedAt }}</span>
            }
            <span class="chip" [class.stale]="detail()!.stale">
              {{ freshness() }}
            </span>
          </div>
          <h1>{{ detail()!.title }}</h1>
          <p class="lede">{{ byline() }}</p>
        </header>

        @if (detail()!.releaseChanges; as changes) {
          <details class="card">
            <summary>What changed in this release</summary>
            <p>{{ changes.previousVersion || '—' }} → {{ changes.currentVersion || '—' }}</p>
            <ul>
              @for (section of changes.changedSections; track section) {
                <li>{{ section }}</li>
              }
            </ul>
          </details>
        }

        @if (detail()!.versionHistory.length) {
          <section class="card">
            <h2>Version history</h2>
            <ul>
              @for (version of detail()!.versionHistory; track version.publishedAt) {
                <li>{{ version.version || 'unversioned' }} · {{ version.publishedAt }}</li>
              }
            </ul>
          </section>
        }

        <kb-article-body [markdown]="detail()!.body" />

        <section class="card">
          <h2>Was this helpful?</h2>
          <div class="row">
            <button type="button" (click)="vote(true)">Yes</button>
            <button type="button" class="ghost" (click)="vote(false)">No</button>
            @if (voteMessage()) {
              <span>{{ voteMessage() }}</span>
            }
          </div>
        </section>
      }
    </article>
  `,
})
export class ArticlePage {
  private readonly route = inject(ActivatedRoute);
  private readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly detail = signal<PublishedArticle | null>(null);
  readonly error = signal<string | null>(null);
  readonly voteMessage = signal<string | null>(null);

  constructor() {
    const slug = this.route.snapshot.paramMap.get('slug') ?? '';
    void this.load(slug);
  }

  documentId(): string {
    const prefix = this.tenant.config()?.docIdPrefix ?? 'KB';
    return `${prefix}-${this.detail()?.slug ?? ''}`;
  }

  freshness(): string {
    const article = this.detail();
    if (!article) return '';
    if (article.stale) return 'Stale';
    if (article.verification?.outcome === 'passed') return 'Verified';
    return 'Unverified';
  }

  byline(): string {
    const name = this.session.displayName();
    return `Reviewed for ${this.detail()?.category ?? 'readers'} · ${name}`;
  }

  async vote(helpful: boolean): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    const response = await fetch(`/api/kb/articles/${encodeURIComponent(slug)}/helpfulness`, {
      method: 'POST',
      headers: this.session.headers(),
      body: JSON.stringify({ helpful }),
    });
    this.voteMessage.set(response.ok ? 'Thanks for the feedback.' : 'Could not record that vote.');
  }

  private async load(slug: string): Promise<void> {
    const response = await fetch(`/api/kb/articles/${encodeURIComponent(slug)}`, {
      headers: this.session.headers(),
    });
    if (!response.ok) {
      this.error.set(response.status === 404 ? 'Article not found.' : 'Could not load article.');
      return;
    }
    this.detail.set(await response.json());
    await fetch(`/api/kb/articles/${encodeURIComponent(slug)}/print`, {
      method: 'POST',
      headers: this.session.headers(),
    });
  }
}
