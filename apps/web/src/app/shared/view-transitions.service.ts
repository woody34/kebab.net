import { Service, inject, signal } from "@angular/core";
import { ArticlesStore } from "../articles.service";
import { sideNavOrder } from "../reader/article-order";
import { ScrollHold } from "./scroll-hold";
import { SEARCH_PARAM } from "../search/search-overlay.service";
import {
  ActivatedRouteSnapshot,
  Router,
  ViewTransitionInfo,
} from "@angular/router";

/**
 * Cross-page motion, built on the browser View Transitions API through the
 * router's `withViewTransitions` hook.
 *
 * The persistent chrome (toolbar, orb field, side nav) carries its own
 * `view-transition-name` so it holds still; only the routed page animates.
 * Direction is derived from route depth and stamped on <html> as `data-vt`
 * so the stylesheet can pick the matching slide:
 *
 *   forward  list → detail            new page enters from the right
 *   back     detail → list            new page enters from the left
 *   sibling  detail → detail          content cross-fades in place
 *   peer     anything else            cross-fade with a slight rise
 */
export type TransitionDirection =
  "forward" | "back" | "sibling" | "peer" | "same";

/** Pass as `NavigationExtras.info` to update the URL without animating. */
export const SKIP_VIEW_TRANSITION = { skipViewTransition: true } as const;

/** Route families whose pages render inside the root snapshot. */
const ROOT_HOSTED = new Set(["articles", "reviews"]);

@Service()
export class ViewTransitions {
  /**
   * Slug whose list row should morph into the article title. Set when a row
   * is clicked (so the old snapshot carries the name) and when an article
   * loads (so the row is named again when the reader comes back).
   */
  readonly hero = signal<string | null>(null);
  /**
   * Bumped on each article-to-article (swap) navigation, so the page can
   * restart the entrance animation of the part the transition leaves live.
   */
  readonly swap = signal(0);
  /** Which way the last swap moved: "next" enters from the right. */
  readonly swapDir = signal<"next" | "prev">("next");
  /** True while a router view transition is running. */
  readonly active = signal(false);
  private readonly router = inject(Router);
  private readonly articles = inject(ArticlesStore);
  private readonly scroll = inject(ScrollHold);

  /**
   * Later in the side nav's reading order slides in from the right, earlier
   * from the left. Unknown slugs (reviews, unpublished) count as "next".
   */
  private swapDirection(from?: string, to?: string): "next" | "prev" {
    const order = sideNavOrder(this.articles.articles());
    const a = order.indexOf(decodeURIComponent(from ?? ""));
    const b = order.indexOf(decodeURIComponent(to ?? ""));
    return a >= 0 && b >= 0 && b < a ? "prev" : "next";
  }

  /**
   * Which breadcrumbs change between two articles, as a `data-crumbs` token
   * list. The title crumb always does; the category crumb only when the
   * articles sit in different categories (or either is unknown).
   */
  private changedCrumbs(from?: string, to?: string): string {
    const list = this.articles.articles();
    const category = (slug?: string) =>
      list.find((a) => a.slug === decodeURIComponent(slug ?? ""))?.category;
    const a = category(from);
    const b = category(to);
    return a && b && a === b ? "page" : "cat page";
  }

  /** Router hook: classify the navigation and clean up when it settles. */
  onCreated({ transition, from, to }: ViewTransitionInfo): void {
    const info = this.router.getCurrentNavigation()?.extras.info as
      { skipViewTransition?: boolean } | undefined;
    if (info?.skipViewTransition) {
      // Typing into search updates ?q= on every keystroke; animating each
      // one would hold the screen on a snapshot and make input feel late.
      transition.skipTransition();
      return;
    }
    const fromSegments = segments(from);
    const toSegments = segments(to);
    const dir = direction(fromSegments, toSegments);
    const root = document.documentElement;
    this.active.set(true);
    void transition.finished.finally(() => this.active.set(false));
    if (dir === "sibling" && ROOT_HOSTED.has(toSegments[0] ?? "")) {
      // Article to article (or review to review): both pages live in the
      // root snapshot, so cross-fading root would ghost one article over
      // the other. "swap" hides the old root outright, slides only the
      // short header block, and the page rises its body in itself.
      const dir = this.swapDirection(fromSegments[1], toSegments[1]);
      root.dataset["vt"] = `swap-${dir}`;
      root.dataset["crumbs"] = this.changedCrumbs(
        fromSegments[1],
        toSegments[1],
      );
      // A reader who has scrolled past the header would otherwise see its
      // old snapshot pop in at the top of the new page before sliding out.
      const header = document.querySelector(".article-top");
      if (header && header.getBoundingClientRect().bottom <= 0) {
        root.dataset["vtHeader"] = "offscreen";
      }
      // Bump only once the old state is captured: the body's entrance
      // animation starts off-screen, and starting it before the capture
      // would snapshot a blank column.
      void transition.ready.then(() => {
        this.swapDir.set(dir);
        this.swap.update((n) => n + 1);
      });
    } else {
      root.dataset["vt"] = dir;
    }
    if (dir === "same") {
      // Only the query changed (a filter, a sort, ?focus=, ?view=). The
      // router still treats it as a new page and would scroll to the top;
      // the reader has not moved, so the scroller is held for the duration
      // and the position is put back should anything else move it.
      this.scroll.held = true;
      keepScroll(transition);
      const search = hasSearch(from) !== hasSearch(to);
      if (viewParam(from) !== viewParam(to) || search) {
        // A preview or the search palette opening or closing: only the
        // media (or the search field) morphs. The chrome gives up its own
        // groups so it dims under the backdrop with the rest of the page
        // instead of floating above it until the end.
        root.dataset["vtPreview"] = "";
      }
      if (search) {
        root.dataset["vtSearch"] = "";
      }
    }
    void transition.finished.finally(() => {
      this.scroll.held = false;
      delete root.dataset["vt"];
      delete root.dataset["crumbs"];
      delete root.dataset["vtHeader"];
      delete root.dataset["vtPreview"];
      delete root.dataset["vtSearch"];
    });
  }
}

/** The `?view=` value (open screenshot or walkthrough) of a snapshot. */
function viewParam(snapshot: ActivatedRouteSnapshot): string | null {
  const root = snapshot.root ?? snapshot;
  const value = root.queryParams["view"];
  return typeof value === "string" ? value : null;
}

/** Whether the search palette is open (`?search=`) in a snapshot. */
function hasSearch(snapshot: ActivatedRouteSnapshot): boolean {
  const root = snapshot.root ?? snapshot;
  return root.queryParams[SEARCH_PARAM] !== undefined;
}

/** URL segments of the whole router tree the snapshot belongs to. */
function segments(snapshot: ActivatedRouteSnapshot): string[] {
  const parts: string[] = [];
  let node: ActivatedRouteSnapshot | null = snapshot.root ?? snapshot;
  while (node) {
    parts.push(...node.url.map((segment) => segment.path));
    node = node.firstChild;
  }
  return parts;
}

export function direction(from: string[], to: string[]): TransitionDirection {
  if (from.length === to.length && from.every((s, i) => s === to[i])) {
    // Only the query changed: filter, sort, or search on the same page.
    return "same";
  }
  // The knowledge base lives at "/" but sits beside Review, Settings, and
  // Control in the toolbar, so the empty path counts as one level deep.
  const depthFrom = Math.max(from.length, 1);
  const depthTo = Math.max(to.length, 1);
  if (depthTo > depthFrom) {
    return "forward";
  }
  if (depthTo < depthFrom) {
    return "back";
  }
  if (depthTo > 1 && to[0] === from[0]) {
    return "sibling";
  }
  return "peer";
}

function keepScroll(transition: ViewTransition): void {
  const top = window.scrollY;
  const restore = (): void => window.scrollTo({ top, behavior: "instant" });
  void transition.updateCallbackDone.then(() => {
    restore();
    requestAnimationFrame(() => {
      restore();
      requestAnimationFrame(restore);
    });
  });
}
