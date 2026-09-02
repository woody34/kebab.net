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
  readonly loading = signal(false);
  private generation = 0;

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      untracked(() => void this.load(uid));
    });
  }

  /** Re-read the published list after a publish so the knowledge base is current. */
  refresh(): Promise<void> {
    return this.load(this.session.identity()?.uid ?? null);
  }

  private async load(uid: string | null): Promise<void> {
    const gen = ++this.generation;
    if (!uid) {
      this.articles.set([]);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    this.loading.set(true);
    try {
      const body = await this.api.get<{ articles: ArticleSummary[] }>(
        "/api/kb/articles",
      );
      if (gen !== this.generation) {
        return;
      }
      this.articles.set(body.articles ?? []);
      this.error.set(null);
    } catch (error) {
      if (gen !== this.generation) {
        return;
      }
      this.articles.set([]);
      this.error.set(describeError(error));
    } finally {
      if (gen === this.generation) {
        this.loading.set(false);
      }
    }
  }
}
