import { Service, computed, effect, inject, signal } from "@angular/core";
import { toSignal } from "@angular/core/rxjs-interop";
import { Router } from "@angular/router";

/** Query parameter that holds the search palette open: `?search=1`. */
export const SEARCH_PARAM = "search";

/**
 * Open/closed state of the search modal, kept in the URL (`?search=1`) so
 * opening and closing are router navigations and run as view transitions:
 * the field the reader pressed, the toolbar pill or the hero bar, morphs
 * into the palette and back. Back closes it, and a shared link opens it.
 */
@Service()
export class SearchOverlay {
  /** Grace after closing before dependent cleanup runs; callers can wait for it. */
  static readonly EXIT_MS = 160;
  private readonly router = inject(Router);
  private readonly params = toSignal(
    this.router.routerState.root.queryParamMap,
    { initialValue: this.router.routerState.root.snapshot.queryParamMap },
  );

  /** Mounted in the DOM. */
  readonly open = computed(() => this.params().has(SEARCH_PARAM));
  /** Kept for callers; the router transition carries the exit now. */
  readonly closing = signal(false).asReadonly();
  readonly active = this.open;

  /**
   * Term a result was just chosen for. The knowledge base keeps filtering by
   * it while the article navigation captures its snapshot, even though ?q=
   * has already been cleared from the URL so Back returns to the full list.
   */
  readonly pending = signal<string | null>(null);

  /**
   * True while the routed page renders its own search control (the KB hero,
   * the 404 card). The toolbar hides its copy so the two morph into each
   * other across the navigation.
   */
  readonly inlineHost = signal(false);

  /**
   * What had focus when the modal opened. A dialog that closes without
   * handing focus back drops a keyboard user at the top of the document
   * (WCAG 2.4.3), and the trigger can be a toolbar button or the hero field.
   */
  private returnFocusTo: HTMLElement | null = null;

  constructor() {
    // One element may carry `view-transition-name: search-field` at a time.
    // While the palette is open its panel has it, so the trigger gives it
    // up (see styles: `[data-search-open]`). The effect runs before the
    // render the transition captures, so both states are consistent.
    effect(() => {
      document.documentElement.toggleAttribute("data-search-open", this.open());
    });
  }

  show(): void {
    if (this.open()) {
      return;
    }
    const active = document.activeElement;
    this.returnFocusTo = active instanceof HTMLElement ? active : null;
    void this.router.navigate([], {
      queryParams: { [SEARCH_PARAM]: "1" },
      queryParamsHandling: "merge",
    });
  }

  /** Leaving for another page: the destination owns focus, not the trigger. */
  releaseFocus(): void {
    this.returnFocusTo = null;
  }

  close(): void {
    if (!this.open()) {
      return;
    }
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    void this.router
      .navigate([], {
        queryParams: { [SEARCH_PARAM]: null },
        queryParamsHandling: "merge",
        replaceUrl: true,
      })
      .then(() => {
        // Only take focus back if the modal still had it; choosing a result
        // navigates, and that page owns focus from then on.
        if (target?.isConnected && document.activeElement !== target) {
          target.focus({ preventScroll: true });
        }
      });
  }
}
