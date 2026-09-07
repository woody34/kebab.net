import { Component, computed, DestroyRef, inject, input } from "@angular/core";
import { Router, RouterLink } from "@angular/router";
import { ArticlesStore, matchesQuery } from "../articles.service";
import { ArticleSummary } from "../models";
import { SideNavComponent } from "./side-nav.component";
import { StatusBlockComponent } from "../shared/status-block.component";
import { SearchOverlay } from "../search/search-overlay.service";
import { TenantStore } from "../tenant.service";
import { ViewTransitions } from "../shared/view-transitions.service";
import { ReaderStore } from "./reader-store.service";
import { HeroNameDirective } from "../shared/hero-name.directive";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import {
  GlassSelectComponent,
  SelectOption,
} from "../shared/glass-select.component";
import { KeyHintDirective } from "../shared/key-hint.directive";
import { IconComponent } from "../shared/icon.component";

export type KbFilter = "all" | "saved";
export type KbSort = "category" | "title" | "newest";

const SORTS: SelectOption<KbSort>[] = [
  { value: "category", label: "Category" },
  { value: "title", label: "Title A–Z" },
  { value: "newest", label: "Newest first" },
];

/**
 * Filter and sort live in the URL (`?filter=saved&sort=title`) so they are
 * shareable and survive reload, and so each change is a router navigation
 * that runs a view transition: every row and category card carries its own
 * transition name, so articles float to their new place.
 */
@Component({
  selector: "kb-knowledge-base",
  imports: [
    RouterLink,
    SideNavComponent,
    StatusBlockComponent,
    HeroNameDirective,
    SlideIndicatorDirective,
    GlassSelectComponent,
    KeyHintDirective,
    IconComponent,
  ],
  template: `
    <main id="kb-main">
      @if (tenant.copy().showSearch) {
        <section class="hero">
          <h1>How can we help?</h1>
          <button
            type="button"
            class="search-trigger glass2"
            (click)="search.show()"
          >
            <kb-icon name="search" [size]="20" />
            <span class="grow">Search the knowledge base</span>
            <kbd kbKey="k">⌘K</kbd>
          </button>
        </section>
      }
      <div class="kb-layout" [class.solo]="!tenant.copy().showSideNav">
        @if (tenant.copy().showSideNav) {
          <kb-side-nav />
        }
        <div class="kb-list">
          <div class="list-head">
            <div>
              <h2 class="page-title">{{ tenant.copy().knowledgeBaseTitle }}</h2>
              <!-- The lede doubles as the status line: active filters take
                   its place so the head never changes height. -->
              <div class="list-status" aria-live="polite">
                @if (filtered()) {
                  <span class="list-count">
                    {{ count() }} {{ count() === 1 ? "article" : "articles" }}
                  </span>
                  @if (category()) {
                    <button
                      type="button"
                      class="filter-chip"
                      (click)="clearCategory()"
                      aria-label="Clear category filter"
                    >
                      <span>{{ category() }}</span>
                      <kb-icon name="close" [size]="11" />
                    </button>
                  }
                  @if (query().q) {
                    <button
                      type="button"
                      class="filter-chip"
                      (click)="clearSearch()"
                      aria-label="Clear search filter"
                    >
                      <kb-icon name="search" [size]="11" [stroke]="2.8" />
                      <span>“{{ query().q }}”</span>
                      <kb-icon name="close" [size]="11" />
                    </button>
                  }
                } @else {
                  <p class="page-lede">{{ tenant.copy().knowledgeBaseLede }}</p>
                }
              </div>
            </div>
            <div class="list-controls">
              <kb-select
                class="sort-select"
                label="Sort articles"
                [options]="sorts"
                [value]="sort()"
                (valueChange)="setSort($event)"
              />
              <div
                class="segmented"
                kbSlideIndicator="button.active"
                role="tablist"
                aria-label="Article filter"
              >
                <button
                  type="button"
                  role="tab"
                  [class.active]="filter() === 'all'"
                  [attr.aria-selected]="filter() === 'all'"
                  (click)="setFilter('all')"
                >
                  All
                </button>
                @if (tenant.copy().showSaved) {
                  <button
                    type="button"
                    role="tab"
                    [class.active]="filter() === 'saved'"
                    [attr.aria-selected]="filter() === 'saved'"
                    (click)="setFilter('saved')"
                  >
                    Saved
                    @if (savedKnown()) {
                      <span class="chip">{{ saved().size }}</span>
                    }
                  </button>
                }
              </div>
            </div>
          </div>
          @switch (listing()) {
            @case ("loading") {
              <div class="stack">
                <kb-status
                  kind="loading"
                  layout="list"
                  title="Loading articles"
                />
              </div>
            }
            @case ("error") {
              <p class="error">{{ store.error() }}</p>
            }
            @case ("empty-saved") {
              <div class="glass status-card">
                <kb-status
                  kind="empty"
                  title="No saved articles yet"
                  lede="Tap Save on any article to keep it here."
                />
              </div>
            }
            @case ("empty-search") {
              <div class="glass status-card">
                <kb-status
                  kind="empty"
                  [title]="'No articles match “' + q() + '”'"
                  lede="Try another word, or request the article from search."
                />
              </div>
            }
            @case ("empty") {
              <div class="glass status-card">
                <kb-status
                  kind="empty"
                  title="No published articles"
                  lede="Approved how-tos appear here after an admin publishes them."
                />
              </div>
            }
            @case ("ready") {
              <div class="stack">
                @for (group of groups(); track group.key) {
                  <section
                    class="list-group"
                    [style.view-transition-name]="'cat-' + ident(group.key)"
                    [style.view-transition-class]="'kb-item'"
                  >
                    <h3 class="group-label">{{ group.label }}</h3>
                    <div class="list-card glass">
                      @for (article of group.articles; track article.slug) {
                        <a
                          class="list-row"
                          [routerLink]="['/articles', article.slug]"
                          [style.view-transition-name]="
                            'row-' + ident(article.slug)
                          "
                          [style.view-transition-class]="'kb-item'"
                          (click)="vt.hero.set(article.slug)"
                        >
                          <span
                            [kbHeroName]="
                              vt.hero() === article.slug
                                ? 'article-title'
                                : null
                            "
                            >{{ article.title }}</span
                          >
                          @if (sort() !== "category") {
                            <span class="chip plain">{{
                              article.category
                            }}</span>
                          }
                          @if (article.stale && tenant.copy().showStale) {
                            <span class="chip stale">Stale</span>
                          }
                          <kb-icon class="chevron" name="chevron" />
                        </a>
                      }
                    </div>
                  </section>
                }
              </div>
            }
          }
        </div>
      </div>
    </main>
  `,
})
export class KnowledgeBasePage {
  readonly tenant = inject(TenantStore);
  readonly store = inject(ArticlesStore);
  readonly search = inject(SearchOverlay);
  readonly vt = inject(ViewTransitions);
  private readonly router = inject(Router);
  readonly reader = inject(ReaderStore);
  readonly sorts = SORTS;

  /** Query params, bound by withComponentInputBinding. */
  readonly filterParam = input<string | undefined>(undefined, {
    alias: "filter",
  });
  readonly sortParam = input<string | undefined>(undefined, { alias: "sort" });
  readonly qParam = input<string | undefined>(undefined, { alias: "q" });
  readonly categoryParam = input<string | undefined>(undefined, {
    alias: "category",
  });

  readonly query = computed(() => ({
    filter: (this.filterParam() === "saved" ? "saved" : "all") as KbFilter,
    sort: parseSort(this.sortParam() ?? null),
    q: this.qParam() ?? "",
    category: this.categoryParam() ?? "",
  }));

  readonly filter = computed<KbFilter>(() => this.query().filter);
  readonly sort = computed<KbSort>(() => this.query().sort);
  /** Search filter: the URL's ?q=, or the term a result was just chosen for. */
  readonly q = computed(() => this.search.pending() ?? this.query().q);
  /** Category filter from a breadcrumb: ?category=Facilities. */
  readonly category = computed(() => this.query().category);
  /** Whether a narrowing filter (category or search) is in the URL. */
  readonly filtered = computed(() => !!(this.category() || this.query().q));
  readonly saved = this.reader.bookmarks;
  readonly savedKnown = this.reader.known;

  readonly groups = computed(() => {
    const saved = this.saved();
    const q = this.q();
    const category = this.category();
    const source = this.store
      .articles()
      .filter((article) => this.filter() !== "saved" || saved.has(article.slug))
      .filter((article) => !category || article.category === category)
      .filter((article) => matchesQuery(article, q));
    return arrange(source, this.sort());
  });

  /** Articles across every group after filters. */
  readonly count = computed(() =>
    this.groups().reduce((n, group) => n + group.articles.length, 0),
  );

  readonly listing = computed(() => {
    // Only the Saved view has nothing to show until bookmarks are known.
    if (
      this.store.loading() ||
      (this.filter() === "saved" && this.reader.loading())
    ) {
      return "loading";
    }
    if (this.store.error()) {
      return "error";
    }
    if (this.groups().length === 0) {
      if (this.q().trim()) {
        return "empty-search";
      }
      return this.filter() === "saved" ? "empty-saved" : "empty";
    }
    return "ready";
  });

  constructor() {
    // The hero carries the search field; the toolbar copy morphs into it.
    this.search.inlineHost.set(true);
    inject(DestroyRef).onDestroy(() => this.search.inlineHost.set(false));
  }

  /** Stable custom-ident for a view-transition-name. */
  ident(value: string): string {
    return value.replace(/[^a-zA-Z0-9_-]+/g, "-");
  }

  clearSearch(): void {
    void this.navigate({ q: null });
  }

  clearCategory(): void {
    void this.navigate({ category: null });
  }

  setFilter(filter: KbFilter): void {
    void this.navigate({ filter: filter === "all" ? null : filter });
  }

  setSort(sort: KbSort): void {
    void this.navigate({ sort: sort === "category" ? null : sort });
  }

  private navigate(
    queryParams: Record<string, string | null>,
  ): Promise<boolean> {
    return this.router.navigate([], {
      queryParams,
      queryParamsHandling: "merge",
    });
  }
}

function parseSort(value: string | null): KbSort {
  return value === "title" || value === "newest" ? value : "category";
}

interface ArticleGroup {
  key: string;
  label: string;
  articles: ArticleSummary[];
}

/** Category sort groups by category; the others are one flat, ordered list. */
export function arrange(
  articles: ArticleSummary[],
  sort: KbSort,
): ArticleGroup[] {
  if (sort === "category") {
    const map = new Map<string, ArticleSummary[]>();
    for (const article of articles) {
      const list = map.get(article.category) ?? [];
      list.push(article);
      map.set(article.category, list);
    }
    return [...map.entries()]
      .sort(([left], [right]) => left.localeCompare(right))
      .map(([category, list]) => ({
        key: category,
        label: category,
        articles: [...list].sort(byTitle),
      }));
  }
  const ordered = [...articles].sort(sort === "title" ? byTitle : byNewest);
  return ordered.length
    ? [
        {
          key: sort,
          label: sort === "title" ? "All articles · A–Z" : "Newest first",
          articles: ordered,
        },
      ]
    : [];
}

function byTitle(a: ArticleSummary, b: ArticleSummary): number {
  return a.title.localeCompare(b.title);
}

function byNewest(a: ArticleSummary, b: ArticleSummary): number {
  const left = a.publishedAt ? Date.parse(a.publishedAt) : 0;
  const right = b.publishedAt ? Date.parse(b.publishedAt) : 0;
  return right - left || byTitle(a, b);
}
