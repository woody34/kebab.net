import { Injectable, signal } from "@angular/core";

/**
 * Open/closed state of the search modal, shared as a signal so any page can
 * summon the modal without a window-level event bus.
 */
@Injectable({ providedIn: "root" })
export class SearchOverlay {
  readonly open = signal(false);

  show(): void {
    this.open.set(true);
  }

  close(): void {
    this.open.set(false);
  }
}
