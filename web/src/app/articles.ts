import { Injectable, effect, inject, signal, untracked } from "@angular/core";
import { ApiService, describeError } from "./api";
import { ArticleSummary } from "./models";
import { SessionStore } from "./session";

/**
 * The one shared copy of the published-article list: the knowledge-base page
 * and the search modal both read from here, so /api/kb/articles is fetched
 * once per session (and again whenever the signed-in identity changes).
 */
@Injectable({ providedIn: "root" })
export class ArticlesStore {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);

  readonly articles = signal<ArticleSummary[]>([]);
  readonly error = signal<string | null>(null);

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      untracked(() => void this.load(uid));
    });
  }

  private async load(uid: string | null): Promise<void> {
    if (!uid) {
      this.articles.set([]);
      this.error.set(null);
      return;
    }
    try {
      const body = await this.api.get<{ articles: ArticleSummary[] }>(
        "/api/kb/articles",
      );
      this.articles.set(body.articles ?? []);
      this.error.set(null);
    } catch (error) {
      this.articles.set([]);
      this.error.set(describeError(error));
    }
  }
}
