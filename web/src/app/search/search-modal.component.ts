import {
  Component,
  ElementRef,
  HostListener,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from "@angular/core";
import { Router } from "@angular/router";
import { ApiService, describeError } from "../api";
import { ArticlesStore } from "../articles";
import { SearchOverlay } from "./search-overlay";

@Component({
  selector: "kb-search-modal",
  template: `
    @if (overlay.open()) {
      <div class="modal" (click)="overlay.close()">
        <div class="card" (click)="$event.stopPropagation()">
          <h2>Search the knowledge base</h2>
          <input
            #query
            [value]="term()"
            (input)="onTerm($event)"
            placeholder="Search articles"
          />
          @if (error()) {
            <p class="error">{{ error() }}</p>
          }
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
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  private readonly store = inject(ArticlesStore);
  readonly overlay = inject(SearchOverlay);
  readonly term = signal("");
  readonly error = signal<string | null>(null);

  private readonly queryInput =
    viewChild<ElementRef<HTMLInputElement>>("query");

  readonly matches = computed(() => {
    const term = this.term().trim().toLowerCase();
    const articles = this.store.articles();
    if (!term) {
      return articles;
    }
    return articles.filter(
      (article) =>
        article.title.toLowerCase().includes(term) ||
        article.category.toLowerCase().includes(term) ||
        article.slug.toLowerCase().includes(term),
    );
  });

  constructor() {
    effect(() => {
      if (this.overlay.open()) {
        afterNextRender(() => this.queryInput()?.nativeElement.focus(), {
          injector: this.injector,
        });
      }
    });
  }

  onTerm(event: Event): void {
    this.term.set((event.target as HTMLInputElement).value);
  }

  @HostListener("document:keydown", ["$event"])
  onKey(event: KeyboardEvent): void {
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
      event.preventDefault();
      this.overlay.show();
    }
    if (event.key === "Escape") {
      this.overlay.close();
    }
  }

  openArticle(slug: string): void {
    this.overlay.close();
    void this.router.navigate(["/articles", slug]);
  }

  async requestArticle(): Promise<void> {
    try {
      await this.api.post("/api/kb/requests", {
        topic: this.term(),
        query: this.term(),
        context: null,
      });
    } catch (requestError) {
      this.error.set(describeError(requestError));
      return;
    }
    this.error.set(null);
    this.overlay.close();
  }
}
