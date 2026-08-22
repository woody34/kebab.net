import { Component, computed, inject } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ArticlesStore } from "../articles";
import { ArticleSummary } from "../models";
import { SearchOverlay } from "../search/search-overlay";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

@Component({
  selector: "kb-knowledge-base",
  imports: [RouterLink],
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

      @if (session.signedOut()) {
        <p class="lede">
          Paste a session token under
          <a routerLink="/account">Account → Session</a>.
        </p>
      } @else if (store.error()) {
        <p class="error">{{ store.error() }}</p>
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
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly store = inject(ArticlesStore);
  private readonly search = inject(SearchOverlay);

  readonly groups = computed(() => {
    const map = new Map<string, ArticleSummary[]>();
    for (const article of this.store.articles()) {
      const list = map.get(article.category) ?? [];
      list.push(article);
      map.set(article.category, list);
    }
    return [...map.entries()]
      .sort(([left], [right]) => left.localeCompare(right))
      .map(([category, articles]) => ({ category, articles }));
  });

  openSearch(): void {
    this.search.show();
  }
}
