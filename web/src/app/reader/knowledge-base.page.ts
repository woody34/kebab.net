import { CommonModule } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

interface ArticleSummary {
  articleId: string;
  slug: string;
  title: string;
  category: string;
  version?: string | null;
  publishedAt?: string | null;
  tags: string[];
  stale: boolean;
}

@Component({
  selector: "kb-knowledge-base",
  standalone: true,
  imports: [CommonModule, RouterLink],
  template: `
    <section>
      <header class="hero">
        <p class="lede">{{ tenant.config()?.logoText ?? "Knowledge Base" }}</p>
        <h1>{{ tenant.config()?.appTitle ?? "Knowledge Base" }}</h1>
        <input
          placeholder="Search articles"
          (focus)="openSearch()"
          (click)="openSearch()"
          readonly
        />
        <button type="button" class="ghost" (click)="openSearch()">
          Search ⌘K
        </button>
      </header>

      @if (error()) {
        <p class="error">{{ error() }}</p>
      } @else {
        <div class="layout">
          <aside>
            <h2>Categories</h2>
            <ul>
              @for (group of groups(); track group.category) {
                <li>
                  <strong
                    >{{ group.category }} ({{ group.articles.length }})</strong
                  >
                  <ul>
                    @for (article of group.articles; track article.slug) {
                      <li>
                        <a [routerLink]="['/articles', article.slug]">{{
                          article.title
                        }}</a>
                      </li>
                    }
                  </ul>
                </li>
              }
            </ul>
          </aside>
          <div>
            @for (group of groups(); track group.category) {
              <section>
                <h2>{{ group.category }}</h2>
                <ul>
                  @for (article of group.articles; track article.slug) {
                    <li>
                      <a [routerLink]="['/articles', article.slug]" class="row">
                        <span>
                          {{ article.title }}
                          @if (article.stale) {
                            <span class="chip stale">Stale</span>
                          }
                        </span>
                        <span>›</span>
                      </a>
                    </li>
                  }
                </ul>
              </section>
            }
          </div>
        </div>
      }
    </section>
  `,
})
export class KnowledgeBasePage {
  private readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly articles = signal<ArticleSummary[]>([]);
  readonly error = signal<string | null>(null);

  readonly groups = computed(() => {
    const map = new Map<string, ArticleSummary[]>();
    for (const article of this.articles()) {
      const list = map.get(article.category) ?? [];
      list.push(article);
      map.set(article.category, list);
    }
    return [...map.entries()]
      .sort(([left], [right]) => left.localeCompare(right))
      .map(([category, articles]) => ({ category, articles }));
  });

  constructor() {
    void this.load();
  }

  openSearch(): void {
    window.dispatchEvent(new CustomEvent("kb:search"));
  }

  private async load(): Promise<void> {
    const response = await fetch("/api/kb/articles", {
      headers: this.session.headers(),
    });
    if (!response.ok) {
      this.error.set("Could not load articles.");
      return;
    }
    const body = (await response.json()) as { articles: ArticleSummary[] };
    this.articles.set(body.articles ?? []);
  }
}
