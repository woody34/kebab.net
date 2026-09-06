import { Injectable, signal } from "@angular/core";
import { Presence } from "../shared/presence";

/**
 * Open/closed state of the search modal, shared as a signal so any page can
 * summon the modal without a window-level event bus. Closing keeps the modal
 * mounted briefly so it can animate out.
 */
@Injectable({ providedIn: "root" })
export class SearchOverlay {
  /** How long the modal takes to animate out; callers can wait for it. */
  static readonly EXIT_MS = 160;
  private readonly presence = new Presence(SearchOverlay.EXIT_MS);

  /** Mounted in the DOM, including while animating out. */
  readonly open = this.presence.mounted;
  /** Animating out; keyboard handling should ignore this phase. */
  readonly closing = this.presence.closing;
  readonly active = this.presence.active;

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

  show(): void {
    if (!this.presence.mounted()) {
      const active = document.activeElement;
      this.returnFocusTo = active instanceof HTMLElement ? active : null;
    }
    this.presence.show();
  }

  /** Leaving for another page: the destination owns focus, not the trigger. */
  releaseFocus(): void {
    this.returnFocusTo = null;
  }

  close(): void {
    this.presence.hide();
    const target = this.returnFocusTo;
    this.returnFocusTo = null;
    // Only take focus back if the modal still had it; choosing a result
    // navigates, and that page owns focus from then on.
    if (target?.isConnected && document.activeElement !== target) {
      target.focus();
    }
  }
}
