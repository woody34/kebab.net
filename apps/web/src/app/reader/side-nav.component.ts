import {
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { toSignal } from "@angular/core/rxjs-interop";
import {
  NavigationEnd,
  Router,
  RouterLink,
  RouterLinkActive,
} from "@angular/router";
import { filter, map } from "rxjs";
import { ArticlesStore } from "../articles";
import { groupByCategory } from "./article-order";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";

@Component({
  selector: "kb-side-nav",
  imports: [RouterLink, RouterLinkActive, SlideIndicatorDirective],
  template: `
    <nav
      class="side-nav glass"
      kbSlideIndicator="a.active"
      aria-label="Knowledge base categories"
    >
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
              <span>{{ titleCase(group.category) }}</span>
              <svg
                aria-hidden="true"
                viewBox="0 0 20 20"
                fill="none"
                width="15"
                height="15"
              >
                <path
                  d="m7.5 15 5-5-5-5"
                  stroke="currentColor"
                  stroke-width="2.2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                />
              </svg>
            </button>
            <div
              class="side-items"
              [class.open]="isOpen(group.category)"
              [attr.inert]="isOpen(group.category) ? null : ''"
            >
              <div class="side-items-inner">
                @for (article of group.articles; track article.slug) {
                  <a
                    [routerLink]="['/articles', article.slug]"
                    routerLinkActive="active"
                  >
                    {{ article.title }}
                  </a>
                }
              </div>
            </div>
          </div>
        }
      }
    </nav>
  `,
})
export class SideNavComponent {
  readonly store = inject(ArticlesStore);
  private readonly router = inject(Router);
  /** Categories start collapsed; only the open article's category unfolds. */
  readonly open = signal<Set<string>>(new Set());
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event) => event instanceof NavigationEnd),
      map(() => this.router.url),
    ),
    { initialValue: this.router.url },
  );

  readonly groups = computed(() => groupByCategory(this.store.articles()));

  constructor() {
    effect(() => {
      const slug = /^\/articles\/([^/?#]+)/.exec(this.url())?.[1];
      const current = slug ? decodeURIComponent(slug) : null;
      const group = this.groups().find((candidate) =>
        candidate.articles.some((article) => article.slug === current),
      );
      // Read the open set untracked: this only reacts to a new article, so
      // the user can still collapse that category by hand afterwards.
      untracked(() => {
        if (group && !this.open().has(group.category)) {
          this.open.update((set) => new Set(set).add(group.category));
        }
      });
    });
  }

  /** "provider access" → "Provider Access"; existing capitals are kept. */
  titleCase(value: string): string {
    return value.replace(
      /(^|\s)(\p{Ll})/gu,
      (_, gap: string, first: string) => gap + first.toUpperCase(),
    );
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
