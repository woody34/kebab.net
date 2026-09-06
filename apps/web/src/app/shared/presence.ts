import { computed, signal } from "@angular/core";

/**
 * Mount/unmount state for an element that should animate out before it is
 * removed. `mounted` drives the `@if`; `closing` drives the exit class and
 * stays true for `exitMs` so the CSS exit animation can finish.
 */
export class Presence {
  readonly mounted = signal(false);
  readonly closing = signal(false);
  /** Mounted and not on its way out: safe to treat as interactive. */
  readonly active = computed(() => this.mounted() && !this.closing());
  private timer: ReturnType<typeof setTimeout> | null = null;

  constructor(private readonly exitMs = 160) {}

  show(): void {
    this.clearTimer();
    this.closing.set(false);
    this.mounted.set(true);
  }

  hide(): void {
    if (!this.mounted() || this.closing()) {
      return;
    }
    this.closing.set(true);
    this.timer = setTimeout(() => {
      this.timer = null;
      this.mounted.set(false);
      this.closing.set(false);
    }, this.exitMs);
  }

  toggle(): void {
    if (this.active()) {
      this.hide();
    } else {
      this.show();
    }
  }

  private clearTimer(): void {
    if (this.timer !== null) {
      clearTimeout(this.timer);
      this.timer = null;
    }
  }
}
