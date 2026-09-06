import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
} from "@angular/core";
import { Location } from "@angular/common";
import { Router } from "@angular/router";
import { SearchOverlay } from "../search/search-overlay";
import { SessionStore } from "../session";
import { ProfileStore } from "../profile";
import { KeyHintDirective } from "../shared/key-hint.directive";

export type ErrorKind = "not-found" | "forbidden";

/** Who a guarded route is for, keyed by the `need` query param guards set. */
const AUDIENCE: Record<string, string> = {
  reviewers: "reviewers and admins",
  admins: "admins",
  root: "the root account",
};

/**
 * Full-page 404 / 403. The kind arrives from route data and `need` (which
 * role a 403 page requires) from the query, both as router input bindings.
 * The 404 shows the address that failed, which is the live location because
 * the wildcard route and the article page both leave the URL untouched.
 */
@Component({
  selector: "kb-error-page",
  imports: [KeyHintDirective],
  template: `
    <main class="error-page glass" role="alert">
      <button
        type="button"
        class="error-back"
        aria-label="Go back"
        (click)="back()"
      >
        <svg
          aria-hidden="true"
          width="18"
          height="18"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="2.4"
          stroke-linecap="round"
          stroke-linejoin="round"
        >
          <path d="M15 5l-7 7 7 7" />
        </svg>
      </button>
      @if (kind() === "forbidden") {
        <span class="error-icon danger lock-anim" aria-hidden="true">
          <svg
            width="26"
            height="26"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
            stroke-linejoin="round"
          >
            <path class="lock-shackle" d="M8 11V8a4 4 0 0 1 8 0v3" />
            <g class="lock-body">
              <rect x="5" y="11" width="14" height="10" rx="2.5" />
              <circle
                class="lock-key"
                cx="12"
                cy="16"
                r="1.2"
                fill="currentColor"
                stroke="none"
              />
            </g>
          </svg>
        </span>
        <p class="eyebrow">403 · Access denied</p>
        <h1>You don’t have access to this page.</h1>
        <p class="error-lede">
          It’s limited to <strong>{{ audience() }}</strong
          >. You’re signed in as
          <strong>{{ profiles.displayName() }}</strong> ({{ session.role() }}).
          If you need access, ask an administrator to update your role.
        </p>
        <div class="error-actions">
          <button type="button" class="secondary" (click)="switchAccount()">
            Switch account
          </button>
        </div>
      } @else {
        <span class="error-icon seek-anim" aria-hidden="true">
          <svg
            width="26"
            height="26"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            stroke-width="2"
            stroke-linecap="round"
          >
            <g class="seek-glass">
              <circle cx="11" cy="11" r="7" />
              <path d="M20 20l-3.5-3.5" />
              <path class="seek-bar" d="M8 11h6" />
            </g>
          </svg>
        </span>
        <p class="eyebrow">404 · Not found</p>
        <h1>We couldn’t find that page.</h1>
        <p class="error-lede">
          It may have been unpublished, moved, or the link is out of date. Check
          the address, or search the knowledge base instead.
        </p>
        <code class="error-path">{{ path() }}</code>
        <div class="error-actions">
          <button
            type="button"
            class="secondary error-search"
            title="Search (⌘K)"
            (click)="search.show()"
          >
            <svg
              aria-hidden="true"
              width="16"
              height="16"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              stroke-width="2.2"
              stroke-linecap="round"
            >
              <circle cx="11" cy="11" r="7" />
              <path d="M20 20l-3.5-3.5" />
            </svg>
            Search <kbd kbKey="k">⌘K</kbd>
          </button>
        </div>
      }
    </main>
  `,
})
export class ErrorPage {
  readonly session = inject(SessionStore);
  readonly profiles = inject(ProfileStore);
  readonly search = inject(SearchOverlay);
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  /** Route data and query params, bound by withComponentInputBinding. */
  readonly kindInput = input<ErrorKind | undefined>(undefined, {
    alias: "kind",
  });
  readonly need = input<string>();
  readonly from = input<string>();

  readonly kind = computed<ErrorKind>(() => this.kindInput() ?? "not-found");
  readonly audience = computed(
    () => AUDIENCE[this.need() ?? ""] ?? "a different role",
  );
  readonly path = computed(() => {
    this.need();
    this.from();
    return window.location.pathname + window.location.search;
  });

  constructor() {
    // The 404 card carries the search field; the toolbar copy morphs into it.
    effect(() => this.search.inlineHost.set(this.kind() === "not-found"));
    inject(DestroyRef).onDestroy(() => this.search.inlineHost.set(false));
  }

  /** Step back within the app; from a cold link, go to the knowledge base. */
  back(): void {
    const state = window.history.state as { navigationId?: number } | null;
    if ((state?.navigationId ?? 1) > 1) {
      this.location.back();
    } else {
      void this.router.navigateByUrl("/");
    }
  }

  async switchAccount(): Promise<void> {
    await this.session.signOut();
    await this.router.navigateByUrl("/login");
  }
}
