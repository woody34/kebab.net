import {
  Component,
  ElementRef,
  HostListener,
  afterNextRender,
  input,
  output,
  signal,
  viewChild,
} from "@angular/core";

/**
 * Full-size view of an article screenshot. The page itself only ever loads a
 * derivative sized for the column; the original — often several megabytes —
 * is fetched here, and only because a reader asked to see it.
 *
 * The small copy stays underneath, scaled up and blurred, so the frame is
 * filled from the first paint rather than flashing empty.
 */
@Component({
  selector: "kb-image-preview",
  template: `
    <div
      class="preview-scrim"
      role="dialog"
      aria-modal="true"
      [attr.aria-label]="alt() || 'Full size image'"
      (click)="onScrim($event)"
    >
      <figure class="preview-frame glass">
        <div class="preview-stage" [class.ready]="loaded()">
          <img
            class="preview-blur"
            [src]="placeholder()"
            alt=""
            aria-hidden="true"
          />
          <img
            class="preview-full"
            [src]="src()"
            [alt]="alt()"
            decoding="async"
            (load)="loaded.set(true)"
            (error)="failed.set(true)"
          />
          @if (!loaded() && !failed()) {
            <p class="preview-status" role="status">Loading full size…</p>
          }
          @if (failed()) {
            <p class="preview-status error" role="status">
              This image could not be loaded.
            </p>
          }
        </div>
        @if (alt()) {
          <figcaption>{{ alt() }}</figcaption>
        }
        <button
          #close
          type="button"
          class="preview-close glass2"
          (click)="closed.emit()"
        >
          Close
        </button>
      </figure>
    </div>
  `,
})
export class ImagePreviewComponent {
  /** Original, full-resolution URL. */
  readonly src = input.required<string>();
  readonly alt = input("");
  /** The already-downloaded derivative, shown blurred while the original loads. */
  readonly placeholder = input("");
  readonly closed = output<void>();

  readonly loaded = signal(false);
  readonly failed = signal(false);

  private readonly close = viewChild<ElementRef<HTMLButtonElement>>("close");

  constructor() {
    // The dialog opens with nothing focusable under the pointer, so focus has
    // to move here or a keyboard user is left behind on the article.
    afterNextRender(() => this.close()?.nativeElement.focus());
  }

  onScrim(event: MouseEvent): void {
    if (event.target === event.currentTarget) {
      this.closed.emit();
    }
  }

  @HostListener("document:keydown", ["$event"])
  onKeydown(event: KeyboardEvent): void {
    if (event.key === "Escape") {
      event.preventDefault();
      this.closed.emit();
      return;
    }

    // Close is the only control in here, so the trap is simply "stay on it".
    if (event.key === "Tab") {
      event.preventDefault();
      this.close()?.nativeElement.focus();
    }
  }
}
