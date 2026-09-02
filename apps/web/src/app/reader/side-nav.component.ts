import { Component, computed, effect, inject, signal } from "@angular/core";
import { RouterLink, RouterLinkActive } from "@angular/router";
import { ArticleSummary } from "../models";
import { ArticlesStore } from "../articles";

@Component({
  selector: "kb-side-nav",
  imports: [RouterLink, RouterLinkActive],
  template: `
    <nav class="side-nav" aria-label="Knowledge base categories">
      @if (store.loading()) {
        <div aria-hidden="true">
          <span class="skeleton-line wide"></span>
          <span class="skeleton-line"></span>
          <span class="skeleton-line mid"></span>
        </div>
      } @else {
        @for (group of groups(); track group.category) {
          <div class="side-cat">
            <button
              type="button"
              class="side-toggle"
              [attr.aria-expanded]="isOpen(group.category)"
              (click)="toggle(group.category)"
            >
              <span>{{ group.category }}</span>
              <svg
                aria-hidden="true"
                viewBox="0 0 20 20"
                fill="none"
                width="15"
                height="15"
              >
                <path
                  d="m7.5 15 5-5-5-5"
                  stroke="#888a8b"
                  stroke-width="1.8"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                />
              </svg>
            </button>
            @if (isOpen(group.category)) {
              <div class="side-items">
                @for (article of group.articles; track article.slug) {
                  <a
                    [routerLink]="['/articles', article.slug]"
                    routerLinkActive="active"
                  >
                    {{ article.title }}
                  </a>
                }
              </div>
            }
          </div>
        }
      }
    </nav>
  `,
})
export class SideNavComponent {
  readonly store = inject(ArticlesStore);
  readonly open = signal<Set<string>>(new Set());
  private seeded = false;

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

  constructor() {
    effect(() => {
      const categories = this.groups().map((group) => group.category);
      if (!this.seeded && categories.length) {
        this.seeded = true;
        this.open.set(new Set(categories));
      }
    });
  }

  isOpen(category: string): boolean {
    return this.open().has(category);
  }

  toggle(category: string): void {
    const next = new Set(this.open());
    if (next.has(category)) {
      next.delete(category);
    } else {
      next.add(category);
    }
    this.open.set(next);
  }
}
