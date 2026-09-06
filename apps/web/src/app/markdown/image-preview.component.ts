import {
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
  viewChild,
} from "@angular/core";

/**
 * Full-size view of an article screenshot. The page itself only ever loads a
 * derivative sized for the column; the original — often several megabytes — is
 * fetched here, and only because a reader asked to see it.
 *
 * A native <dialog> opened with showModal(), not a fixed-position scrim. The
 * component renders deep inside the article body, and a positioned ancestor
 * anywhere above it forms a stacking context that a z-index cannot escape —
 * which is how this ended up painting underneath the toolbar. The top layer is
 * outside that hierarchy entirely, and brings Escape, the inert background and
 * focus containment with it.
 */
@Component({
  selector: "kb-image-preview",
  template: `
    <dialog
      #dialog
      class="preview-dialog"
      [attr.aria-label]="alt() || 'Full size image'"
      (click)="onBackdrop($event)"
      (close)="closed.emit()"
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
          (click)="dismiss()"
        >
          Close
        </button>
      </figure>
    </dialog>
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

  private readonly dialog =
    viewChild.required<ElementRef<HTMLDialogElement>>("dialog");
  private readonly close = viewChild<ElementRef<HTMLButtonElement>>("close");

  constructor() {
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      // Nothing under the pointer is focusable, so focus has to be placed or a
      // keyboard user is left behind on the article.
      this.close()?.nativeElement.focus();
    });

    // Navigating away while the dialog is open would otherwise leave the top
    // layer occupied by a detached element.
    inject(DestroyRef).onDestroy(() => this.dialog().nativeElement.close());
  }

  dismiss(): void {
    this.dialog().nativeElement.close();
  }

  /**
   * With showModal(), a click on the backdrop lands on the dialog itself —
   * the frame inside it is what catches clicks on the content.
   */
  onBackdrop(event: MouseEvent): void {
    if (event.target === this.dialog().nativeElement) {
      this.dismiss();
    }
  }
}
