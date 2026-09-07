import { Service, effect, inject, signal, untracked } from "@angular/core";
import { describeError } from "./api.service";
import { DataCache } from "./data-cache.service";
import { ArticleSummary } from "./models";
import { SessionStore } from "./session.service";
import { Latest } from "./shared/latest";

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

/**
 * The one shared copy of the published-article list: the knowledge-base page
 * and the search modal both read from here. The list comes through KbCache,
 * so it is fetched once per session and again whenever the cache is
 * invalidated (a review action) or the signed-in identity changes.
 */
@Service()
export class ArticlesStore {
  private readonly cache = inject(DataCache).scope("kb");
  private readonly session = inject(SessionStore);

  readonly articles = signal<ArticleSummary[]>([]);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);
  private readonly latest = new Latest();

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      this.cache.version();
      untracked(() => void this.load(uid));
    });
  }

  /** Drop the cached knowledge base and re-read the published list. */
  refresh(): Promise<void> {
    this.cache.invalidate();
    return this.load(this.session.identity()?.uid ?? null);
  }

  private async load(uid: string | null): Promise<void> {
    const current = this.latest.begin();
    if (!uid) {
      this.articles.set([]);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    const { error } = await this.cache.load<{ articles: ArticleSummary[] }>(
      "/api/kb/articles",
      (body) => {
        this.articles.set(body.articles ?? []);
        this.error.set(null);
      },
      { loading: this.loading, current },
    );
    if (error) {
      this.articles.set([]);
      this.error.set(describeError(error));
    }
  }
}
