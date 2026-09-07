import { Service, inject } from "@angular/core";
import { ViewportScroller } from "@angular/common";

/**
 * Raised while a navigation must not move the page: a filter, a sort, or a
 * screenshot opening or closing. The router scrolls to the top on every
 * navigation end, and a view transition captures its new state around that
 * moment, so the target of a morph would be measured on a page scrolled to
 * the top and then put back: the card seemed to leave for the bottom of the
 * screen and float home. Holding the scroll keeps the capture honest.
 */
@Service()
export class ScrollHold {
  held = false;
}

/**
 * The router's scroller, minus the scroll-to-top while {@link ScrollHold}
 * is raised. Everything else matches the browser default.
 */
export class HeldViewportScroller implements ViewportScroller {
  private readonly hold = inject(ScrollHold);
  private offset: () => [number, number] = () => [0, 0];

  setOffset(offset: [number, number] | (() => [number, number])): void {
    this.offset = Array.isArray(offset) ? () => offset : offset;
  }

  getScrollPosition(): [number, number] {
    return [window.scrollX, window.scrollY];
  }

  scrollToPosition(position: [number, number], options?: ScrollOptions): void {
    if (this.hold.held) {
      return;
    }
    window.scrollTo({ left: position[0], top: position[1], ...options });
  }

  scrollToAnchor(anchor: string, options?: ScrollOptions): void {
    const target =
      document.getElementById(anchor) ??
      document.getElementsByName(anchor).item(0);
    if (!target) {
      return;
    }
    const rect = target.getBoundingClientRect();
    const [left, top] = this.offset();
    window.scrollTo({
      left: rect.left + window.scrollX - left,
      top: rect.top + window.scrollY - top,
      ...options,
    });
  }

  setHistoryScrollRestoration(scrollRestoration: "auto" | "manual"): void {
    history.scrollRestoration = scrollRestoration;
  }
}
