import { Service, computed, inject } from "@angular/core";
import { DataCache } from "./data-cache.service";
import { ArticleSummary } from "./models";
import { SessionStore } from "./session.service";
import {
  cachedResource,
  errorText,
  firstLoad,
  valueOr,
} from "./shared/cached-resource";

/** Case-insensitive match on title, category, or slug; empty term matches all. */
export function matchesQuery(article: ArticleSummary, term: string): boolean {
  const needle = term.trim().toLowerCase();
  if (!needle) {
    return true;
  }
  return (
    article.title.toLowerCase().includes(needle) ||
    article.category.toLowerCase().includes(needle) ||
    article.slug.toLowerCase().includes(needle)
  );
}

interface PublishedList {
  articles: ArticleSummary[];
}

const EMPTY: PublishedList = { articles: [] };

/**
 * The one shared copy of the published-article list: the knowledge-base page
 * and the search modal both read from here. The list comes through the kb
 * cache scope, so it is fetched once per session and again whenever that
 * scope is invalidated (a review action) or the signed-in identity changes.
 */
@Service()
export class ArticlesStore {
  private readonly cache = inject(DataCache).scope("kb");
  private readonly session = inject(SessionStore);

  private readonly published = cachedResource<PublishedList>(
    this.cache,
    () => (this.session.identity() ? "/api/kb/articles" : undefined),
    EMPTY,
  );
  private readonly list = valueOr(this.published, EMPTY);

  readonly articles = computed(() => this.list().articles ?? []);
  readonly error = errorText(this.published);
  readonly loading = firstLoad(this.published);

  /** Drop the cached knowledge base; the list re-reads behind what is shown. */
  refresh(): void {
    this.cache.invalidate();
  }
}
