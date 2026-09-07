import { Component, booleanAttribute, input, output } from "@angular/core";

/**
 * Shared loading, empty, and error copy. Loading must not reuse empty copy —
 * list pages used to render "Nothing in review" against an unfetched [].
 * Errors are the page-level notice for a failed load; mutation failures go
 * to toasts instead.
 */
@Component({
  selector: "kb-status",
  template: `
    @if (kind() === "loading" && layout() === "list") {
      <div
        class="list-card glass"
        role="status"
        aria-live="polite"
        aria-busy="true"
      >
        <span class="sr-only">{{ title() }}</span>
        <div class="skeleton-row"></div>
        <div class="skeleton-row"></div>
        <div class="skeleton-row"></div>
      </div>
    } @else if (kind() === "loading") {
      <div
        class="status-block"
        role="status"
        aria-live="polite"
        aria-busy="true"
      >
        <div class="skeleton-stack" aria-hidden="true">
          <span class="skeleton-line wide"></span>
          <span class="skeleton-line"></span>
          <span class="skeleton-line mid"></span>
        </div>
        <p class="status-title">{{ title() }}</p>
      </div>
    } @else if (kind() === "error") {
      <p class="notice" role="alert">
        {{ title() }}
        @if (dismissible()) {
          <button type="button" class="linkish" (click)="dismissed.emit()">
            Dismiss
          </button>
        }
      </p>
    } @else {
      <div class="status-block" [class.compact]="layout() === 'list'">
        <p class="status-title">{{ title() }}</p>
        @if (lede()) {
          <p class="status-lede">{{ lede() }}</p>
        }
        <ng-content />
      </div>
    }
  `,
})
export class StatusBlockComponent {
  readonly kind = input<"empty" | "loading" | "error">("empty");
  readonly layout = input<"page" | "list">("page");
  readonly title = input.required<string>();
  readonly lede = input<string | null>(null);
  /** Error only: offer a Dismiss control that emits `dismissed`. */
  readonly dismissible = input(false, { transform: booleanAttribute });
  readonly dismissed = output<void>();
}
