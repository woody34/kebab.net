import { DOCUMENT } from "@angular/common";
import {
  DestroyRef,
  Directive,
  Injectable,
  effect,
  inject,
  input,
  signal,
} from "@angular/core";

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
@Injectable({ providedIn: "root" })
export class Shortcuts {
  /** Last press, with a counter so repeats of the same key still notify. */
  readonly pressed = signal<{ key: ShortcutKey; seq: number } | null>(null);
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
      const key = classify(event);
      if (key) {
        this.pressed.set({ key, seq: ++this.seq });
      }
    };
    // Capture phase: handlers that stop propagation must not hide the press.
    document.addEventListener("keydown", listener, true);
    inject(DestroyRef).onDestroy(() =>
      document.removeEventListener("keydown", listener, true),
    );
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
 * anywhere on the page.
 */
@Directive({
  selector: "kbd[kbKey]",
  host: { "[class.pressed]": "pressedNow()" },
})
export class KeyHintDirective {
  readonly kbKey = input.required<string>();
  readonly pressedNow = signal(false);
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor() {
    const shortcuts = inject(Shortcuts);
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
