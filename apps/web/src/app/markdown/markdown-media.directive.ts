import {
  DestroyRef,
  Directive,
  ElementRef,
  NgZone,
  inject,
  output,
} from "@angular/core";
import { PREVIEW_WIDTH, derivativeUrl } from "./safe-markdown";

/** What the reader asked to see full size. */
export interface ImagePreviewRequest {
  /** The wide derivative to fetch. */
  src: string;
  alt: string;
  /**
   * The candidate the column is already showing. It is in cache by definition —
   * the reader just clicked it — so the preview frame is never empty while the
   * wide one arrives.
   */
  placeholder: string;
}

/**
 * Article bodies are bound with `[innerHTML]`, which puts them through
 * Angular's HTML sanitiser. That allowlist keeps an image's `alt`, `src`,
 * `srcset`, `sizes`, `width` and `height` and throws away everything else —
 * `loading`, `decoding`, and any wrapping `<button>` included. So the markup
 * carries only the parts the sanitiser respects, and this directive adds the
 * behaviour to the real DOM once it exists.
 *
 * Three jobs:
 *  - Wrap each stored screenshot in a button, so opening it full size is a
 *    real control a keyboard reaches rather than a click handler on an image.
 *  - Toggle load state, because `load` and `error` do not bubble and can only
 *    be caught in the capture phase. The class drives the shimmer that
 *    occupies the reserved box until the bytes arrive.
 *  - Turn activation into a preview request, so the page keeps the small
 *    derivative and the original is fetched only when someone wants to look.
 */
@Directive({ selector: "[kbMarkdownMedia]" })
export class MarkdownMediaDirective {
  readonly preview = output<ImagePreviewRequest>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly zone = inject(NgZone);

  /** Guards the observer against the mutations this directive makes itself. */
  private upgrading = false;

  constructor() {
    const element = this.host.nativeElement;
    const settle = (event: Event): void => {
      const image = event.target;
      if (image instanceof HTMLImageElement) {
        image.classList.add(event.type === "error" ? "is-failed" : "is-loaded");
      }
    };

    // Outside Angular: a page of screenshots would otherwise run change
    // detection once per image, for state only CSS reads.
    this.zone.runOutsideAngular(() => {
      element.addEventListener("load", settle, true);
      element.addEventListener("error", settle, true);
    });

    const observer = new MutationObserver(() => this.upgrade());
    this.upgrade();
    observer.observe(element, { childList: true, subtree: true });

    element.addEventListener("click", this.onClick);

    inject(DestroyRef).onDestroy(() => {
      observer.disconnect();
      element.removeEventListener("load", settle, true);
      element.removeEventListener("error", settle, true);
      element.removeEventListener("click", this.onClick);
    });
  }

  private upgrade(): void {
    if (this.upgrading) {
      return;
    }

    this.upgrading = true;
    try {
      for (const image of this.host.nativeElement.querySelectorAll("img")) {
        this.hint(image);
        this.wrap(image);
      }
    } finally {
      this.upgrading = false;
    }
  }

  /**
   * Screenshots sit well below the fold in an article and are the heaviest
   * thing on the page, so they wait until they are approached.
   */
  private hint(image: HTMLImageElement): void {
    if (!image.hasAttribute("loading")) {
      image.setAttribute("loading", "lazy");
      image.setAttribute("decoding", "async");
    }

    // An image served from cache can finish before the listener above exists,
    // which would otherwise leave the shimmer up forever.
    if (image.complete && image.naturalWidth > 0) {
      image.classList.add("is-loaded");
    }
  }

  private wrap(image: HTMLImageElement): void {
    if (image.parentElement?.classList.contains("img-zoom")) {
      return;
    }

    // Only a stored asset has a larger original worth opening; an image from
    // anywhere else is already whatever size it is.
    const source = image.getAttribute("src") ?? "";
    if (!source.startsWith("/assets/")) {
      return;
    }

    // The preview wants more pixels than the column shows, not the untouched
    // upload: a 2880px screenshot is a 185 KB PNG at source and a 35 KB WebP at
    // the widest derivative, and no dialog on any display shows the difference.
    // Anything already narrower than that comes back at its own size, still
    // in the negotiated format, because the endpoint refuses to upscale.
    const original = source.split("?")[0] ?? source;
    const full = derivativeUrl(original, PREVIEW_WIDTH);
    const alt = image.getAttribute("alt") ?? "";
    const button = document.createElement("button");
    button.type = "button";
    button.className = "img-zoom";
    button.dataset["full"] = full;
    button.dataset["alt"] = alt;
    button.setAttribute(
      "aria-label",
      alt ? `View full size: ${alt}` : "View full size",
    );
    image.replaceWith(button);
    button.append(image);
  }

  private readonly onClick = (event: Event): void => {
    const target = event.target;
    const button =
      target instanceof Element ? target.closest("button.img-zoom") : null;
    if (!(button instanceof HTMLElement)) {
      return;
    }

    const src = button.dataset["full"];
    if (!src) {
      return;
    }

    // Read the placeholder now rather than at wrap time: srcset means the
    // browser, not this code, chose which candidate it actually downloaded.
    const image = button.querySelector("img");
    const placeholder = image?.currentSrc || image?.src || "";

    event.preventDefault();
    this.zone.run(() =>
      this.preview.emit({
        src,
        alt: button.dataset["alt"] ?? "",
        placeholder,
      }),
    );
  };
}
