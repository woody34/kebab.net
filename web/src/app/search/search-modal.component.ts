import { CommonModule } from "@angular/common";
import { Component, HostListener, inject, signal } from "@angular/core";
import { Router } from "@angular/router";
import { SessionStore } from "../session";

interface ArticleSummary {
  articleId: string;
  slug: string;
  title: string;
  category: string;
}

@Component({
  selector: "kb-search-modal",
  standalone: true,
  imports: [CommonModule],
  template: `
    @if (open()) {
      <div class="modal" (click)="close()">
        <div class="card" (click)="$event.stopPropagation()">
          <h2>Search the knowledge base</h2>
          <input
            #query
            [value]="term()"
            (input)="onTerm($event)"
            placeholder="Search articles"
            autofocus
          />
          @if (matches().length === 0 && term().trim()) {
            <p>No articles match that search.</p>
            <button type="button" (click)="requestArticle()">
              Request an article
            </button>
          } @else {
            <ul class="cards">
              @for (article of matches(); track article.slug) {
                <li>
                  <button
                    type="button"
                    class="ghost"
                    (click)="openArticle(article.slug)"
                  >
                    {{ article.title }}
                  </button>
                </li>
              }
            </ul>
          }
        </div>
      </div>
    }
  `,
})
export class SearchModalComponent {
  private readonly session = inject(SessionStore);
  private readonly router = inject(Router);
  readonly open = signal(false);
  readonly term = signal("");
  readonly articles = signal<ArticleSummary[]>([]);

  constructor() {
    window.addEventListener("kb:search", () => this.show());
    void this.load();
  }

  onTerm(event: Event): void {
    this.term.set((event.target as HTMLInputElement).value);
  }

  matches(): ArticleSummary[] {
    const term = this.term().trim().toLowerCase();
    if (!term) return this.articles();
    return this.articles().filter(
      (article) =>
        article.title.toLowerCase().includes(term) ||
        article.category.toLowerCase().includes(term) ||
        article.slug.toLowerCase().includes(term),
    );
  }

  @HostListener("document:keydown", ["$event"])
  onKey(event: KeyboardEvent): void {
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
      event.preventDefault();
      this.show();
    }
    if (event.key === "Escape") {
      this.close();
    }
  }

  show(): void {
    this.open.set(true);
  }

  close(): void {
    this.open.set(false);
  }

  openArticle(slug: string): void {
    this.close();
    void this.router.navigate(["/articles", slug]);
  }

  async requestArticle(): Promise<void> {
    await fetch("/api/kb/requests", {
      method: "POST",
      headers: this.session.headers(),
      body: JSON.stringify({
        topic: this.term(),
        query: this.term(),
        context: null,
      }),
    });
    this.close();
  }

  private async load(): Promise<void> {
    const response = await fetch("/api/kb/articles", {
      headers: this.session.headers(),
    });
    if (!response.ok) return;
    const body = (await response.json()) as { articles: ArticleSummary[] };
    this.articles.set(body.articles ?? []);
  }
}
