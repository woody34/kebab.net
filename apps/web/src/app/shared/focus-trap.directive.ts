import { Directive, ElementRef, inject } from "@angular/core";

const FOCUSABLE =
  'a[href], button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])';

/**
 * Keeps Tab inside a dialog: from the last control it wraps to the first,
 * and Shift+Tab from the first wraps to the last. Pair with `kbDismissable`,
 * which moves focus in on open and out on close.
 */
@Directive({
  selector: "[kbFocusTrap]",
  host: { "(keydown)": "onKeydown($event)" },
})
export class FocusTrapDirective {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  onKeydown(event: KeyboardEvent): void {
    if (event.key !== "Tab") {
      return;
    }
    const focusable = [
      ...this.host.nativeElement.querySelectorAll<HTMLElement>(FOCUSABLE),
    ];
    if (focusable.length === 0) {
      event.preventDefault();
      return;
    }
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    const current = document.activeElement;
    if (
      event.shiftKey &&
      (current === first || current === this.host.nativeElement)
    ) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && current === last) {
      event.preventDefault();
      first.focus();
    }
  }
}
