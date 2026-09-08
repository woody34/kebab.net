import {
  DestroyRef,
  Directive,
  Service,
  effect,
  inject,
  input,
  signal,
  DOCUMENT,
} from "@angular/core";
import { shortcutModifier } from "./platform";

/** Logical names for the shortcuts the UI shows hints for. */
export type ShortcutKey = "k" | "up" | "down" | "enter" | "esc" | "slash";

/** Whether a key press landed in something the user is typing into. */
export function isEditable(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) {
    return false;
  }
  return (
    target.isContentEditable ||
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    target instanceof HTMLSelectElement
  );
}

/**
 * Watches the document for the shortcuts the app advertises and announces
 * each press, so every visible hint for that key can react at once.
 */
@Service()
export class Shortcuts {
  /** Last press, with a counter so repeats of the same key still notify. */
  readonly pressed = signal<{ key: ShortcutKey; seq: number } | null>(null);
  /**
   * The platform's shortcut modifier (⌘ on a Mac, Ctrl elsewhere) is being
   * held: every hint pulses until it is let go, so the shortcuts show
   * themselves the moment someone reaches for one.
   */
  readonly modifierHeld = signal(false);
  private seq = 0;

  /**
   * For a component that handles a shortcut the document listener would
   * not count, such as "/" inside the assistant's own field: the hints
   * should still light up.
   */
  announce(key: ShortcutKey): void {
    this.pressed.set({ key, seq: ++this.seq });
  }

  constructor() {
    const document = inject(DOCUMENT);
    const listener = (event: KeyboardEvent): void => {
      if (event.repeat) {
        return;
      }
      const key = classify(event);
      if (key) {
        this.pressed.set({ key, seq: ++this.seq });
      }
    };
    // Capture phase: handlers that stop propagation must not hide the press.
    document.addEventListener("keydown", listener, true);

    const modifier = shortcutModifier(document.defaultView?.navigator);
    const down = (event: KeyboardEvent): void => {
      if (event.key === modifier) {
        this.modifierHeld.set(true);
      }
    };
    const up = (event: KeyboardEvent): void => {
      if (event.key === modifier) {
        this.modifierHeld.set(false);
      }
    };
    // A keyup can be missed (an app switch, a system shortcut); losing focus
    // or visibility releases the hold so the hints never pulse forever.
    const release = (): void => this.modifierHeld.set(false);
    const view = document.defaultView;
    document.addEventListener("keydown", down, true);
    document.addEventListener("keyup", up, true);
    view?.addEventListener("blur", release);
    document.addEventListener("visibilitychange", release);
    inject(DestroyRef).onDestroy(() => {
      document.removeEventListener("keydown", listener, true);
      document.removeEventListener("keydown", down, true);
      document.removeEventListener("keyup", up, true);
      view?.removeEventListener("blur", release);
      document.removeEventListener("visibilitychange", release);
    });
  }
}

function classify(event: KeyboardEvent): ShortcutKey | null {
  const modifier = event.metaKey || event.ctrlKey;
  if (modifier && event.key.toLowerCase() === "k") {
    return "k";
  }
  if (modifier || event.altKey) {
    return null;
  }
  switch (event.key) {
    case "ArrowUp":
      return "up";
    case "ArrowDown":
      return "down";
    case "Enter":
      return "enter";
    case "Escape":
      return "esc";
    case "/":
      // Typing a slash into a field is not the shortcut.
      return isEditable(event.target) ? null : "slash";
    default:
      return null;
  }
}

/**
 * Put on a <kbd> hint: `kbKey="k"` or several, `kbKey="up down"`. The hint
 * gets a `pressed` class for a moment whenever one of its keys is pressed
 * anywhere on the page, and a `holding` class while the platform's shortcut
 * modifier is held down.
 */
@Directive({
  selector: "kbd[kbKey]",
  host: {
    "[class.pressed]": "pressedNow()",
    "[class.holding]": "holding()",
  },
})
export class KeyHintDirective {
  readonly kbKey = input.required<string>();
  readonly pressedNow = signal(false);
  private readonly shortcuts = inject(Shortcuts);
  /** The modifier is down: pulse, the way every other hint on the page does. */
  readonly holding = this.shortcuts.modifierHeld;
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    const shortcuts = this.shortcuts;
    effect(() => {
      const press = shortcuts.pressed();
      if (!press || !this.kbKey().split(/\s+/).includes(press.key)) {
        return;
      }
      // Restart cleanly on rapid repeats: drop the class for a frame first.
      if (this.timer !== null) {
        clearTimeout(this.timer);
      }
      this.pressedNow.set(false);
      requestAnimationFrame(() => this.pressedNow.set(true));
      this.timer = setTimeout(() => {
        this.pressedNow.set(false);
        this.timer = null;
      }, 420);
    });
    inject(DestroyRef).onDestroy(() => {
      if (this.timer !== null) {
        clearTimeout(this.timer);
      }
    });
  }
}
