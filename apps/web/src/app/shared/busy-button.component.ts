import { Component, computed, input } from "@angular/core";

/**
 * A button that takes part in a page's one-at-a-time mutation state.
 *
 * Pages keep a `busy` signal naming the mutation in flight (see
 * `runExclusive`). Every button on the page disables while anything is
 * busy, and the one whose `key` matches shows its `active` label and the
 * `busy` class its icon animation keys on. Project an icon before the label
 * if the button has one.
 *
 *   <button kbBusyButton [busy]="busy()" key="save" idle="Save" active="Saving…"
 *           class="primary" type="submit" />
 */
@Component({
  selector: "button[kbBusyButton]",
  host: {
    "[disabled]": "disabled()",
    "[class.busy]": "running()",
    "[attr.aria-busy]": "running() || null",
  },
  template: `<ng-content />{{ label() }}`,
})
export class BusyButtonComponent {
  /** The page's in-flight mutation, or null when idle. */
  readonly busy = input.required<string | null>();
  /** The mutation this button starts. */
  readonly key = input.required<string>();
  readonly idle = input.required<string>();
  /** Shown while this button's own mutation runs; defaults to `idle…`. */
  readonly active = input<string | null>(null);
  /** Extra reason to disable, beyond the page being busy. */
  readonly blocked = input(false);

  readonly running = computed(() => this.busy() === this.key());
  readonly disabled = computed(() => this.busy() !== null || this.blocked());
  readonly label = computed(() =>
    this.running() ? (this.active() ?? `${this.idle()}…`) : this.idle(),
  );
}
