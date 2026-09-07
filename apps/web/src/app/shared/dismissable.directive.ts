import {
  DestroyRef,
  Directive,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
} from "@angular/core";
import { Presence } from "./presence";

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * The manners every popover and floating panel share: a pointer down
 * outside closes it, so does Escape, focus moves in when it opens and goes
 * back to whatever opened it when it leaves.
 *
 * Put it on the element that appears and disappears (the thing inside the
 * `@if`), not on its trigger. Give it the trigger as `dismissIgnore` so a
 * click on the trigger while open reaches the toggle instead of closing
 * and immediately reopening. Pass the `Presence` to hide, or listen to
 * `dismissed` and close it your own way; both work together.
 *
 *   <div class="pop" [kbDismissable]="inboxPop" [dismissIgnore]="bell">
 */
@Directive({
  selector: "[kbDismissable]",
  host: {
    "(document:pointerdown)": "onPointerDown($event)",
    "(document:keydown.escape)": "onEscape($event)",
  },
})
export class DismissableDirective {
  /** Hidden on dismiss; leave empty to handle `dismissed` yourself. */
  readonly presence = input<Presence | "" | null>(null, {
    alias: "kbDismissable",
  });
  /** The trigger: pointer events on it are not "outside". */
  readonly ignore = input<Element | null | undefined>(null, {
    alias: "dismissIgnore",
  });
  /**
   * Where focus lands on open: a selector inside the host, else the first
   * focusable descendant, else the host itself. False leaves focus alone
   * (a listbox that keeps focus on its combobox).
   */
  readonly focusFirst = input<string | boolean>(true);
  /** Hand focus back to the opener when the element leaves. */
  readonly restoreFocus = input(true);
  readonly dismissed = output<void>();

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  /** What had focus when this opened; the trigger, in practice. */
  private readonly opener: HTMLElement | null;

  constructor() {
    const active = document.activeElement;
    this.opener =
      active instanceof HTMLElement && active !== document.body
        ? active
        : elementOf(this.ignore());
    afterNextRender(() => this.focusInside());
    inject(DestroyRef).onDestroy(() => this.restore());
  }

  private dismiss(): void {
    const presence = this.presence();
    if (presence) {
      presence.hide();
    }
    this.dismissed.emit();
  }

  onPointerDown(event: Event): void {
    const path = event.composedPath();
    const ignore = this.ignore();
    if (
      path.includes(this.host.nativeElement) ||
      (ignore && path.includes(ignore)) ||
      kept(path)
    ) {
      return;
    }
    this.dismiss();
  }

  onEscape(event: Event): void {
    if (kept(event.composedPath())) {
      return;
    }
    event.preventDefault();
    this.dismiss();
  }

  private focusInside(): void {
    const want = this.focusFirst();
    if (want === false) {
      return;
    }
    const root = this.host.nativeElement;
    const target =
      (typeof want === "string"
        ? root.querySelector<HTMLElement>(want)
        : null) ??
      root.querySelector<HTMLElement>(FOCUSABLE) ??
      root;
    if (target === root && !root.hasAttribute("tabindex")) {
      root.setAttribute("tabindex", "-1");
    }
    target.focus({ preventScroll: true });
  }

  /**
   * Only take focus back if this element still had it (or it was lost to
   * the document). Choosing a result that navigates hands focus to the new
   * page, which then owns it.
   */
  private restore(): void {
    if (!this.restoreFocus()) {
      return;
    }
    const active = document.activeElement;
    const lost =
      !active ||
      active === document.body ||
      this.host.nativeElement.contains(active);
    if (lost && this.opener?.isConnected) {
      this.opener.focus();
    }
  }
}

/**
 * A layer marked `data-dismiss-keep` (the agent's confirm dialog) sits on
 * top of everything; answering it is not a click "outside" the panel that
 * asked, and its Escape is its own.
 */
function kept(path: EventTarget[]): boolean {
  return path.some(
    (node) => node instanceof Element && node.hasAttribute("data-dismiss-keep"),
  );
}

function elementOf(value: Element | null | undefined): HTMLElement | null {
  return value instanceof HTMLElement ? value : null;
}
