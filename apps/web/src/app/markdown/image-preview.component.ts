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
import { KeyHintDirective } from "../shared/key-hint.directive";

/** How long the close control shows its press before the dialog goes. */
const PRESS_MS = 180;

/**
 * Full-size view of an article screenshot. The page itself only ever loads a
 * derivative sized for the column; the far larger one — several megabytes at
 * source — is fetched here, and only because a reader asked to see it.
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
  imports: [KeyHintDirective],
  template: `
    <dialog
      #dialog
      class="preview-dialog"
      [attr.aria-label]="alt() || 'Full size image'"
      (click)="onBackdrop($event)"
      (cancel)="onCancel($event)"
      (close)="closed.emit()"
    >
      <figure
        #frame
        class="preview-frame glass"
        tabindex="-1"
        style="view-transition-name: preview-image"
      >
        <div class="preview-bar">
          <button
            type="button"
            class="preview-close glass2"
            [class.pressed]="pressed()"
            (click)="dismiss()"
          >
            Close <kbd kbKey="esc">esc</kbd>
          </button>
        </div>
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
      </figure>
    </dialog>
  `,
})
export class ImagePreviewComponent {
  /** The widest derivative, fetched only because a reader asked to look. */
  readonly src = input.required<string>();
  readonly alt = input("");
  /** The already-downloaded derivative, shown blurred while the original loads. */
  readonly placeholder = input("");
  readonly closed = output<void>();

  readonly loaded = signal(false);
  readonly failed = signal(false);
  /** The close control lights up for a beat before the dialog leaves. */
  readonly pressed = signal(false);
  private closing = false;

  private readonly dialog =
    viewChild.required<ElementRef<HTMLDialogElement>>("dialog");
  private readonly frame = viewChild.required<ElementRef<HTMLElement>>("frame");

  constructor() {
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      // Focus has to land somewhere or a keyboard user is left behind on the
      // article. The frame takes it silently; a Tab reaches Close, and the
      // button only shows its ring when reached that way.
      this.frame().nativeElement.focus({ preventScroll: true });
    });

    // Navigating away while the dialog is open would otherwise leave the top
    // layer occupied by a detached element.
    inject(DestroyRef).onDestroy(() => this.dialog().nativeElement.close());
  }

  /** Show the press on the close control, then close. */
  dismiss(): void {
    if (this.closing) {
      return;
    }
    this.closing = true;
    this.pressed.set(true);
    setTimeout(() => this.dialog().nativeElement.close(), PRESS_MS);
  }

  /**
   * Escape: the browser would close the dialog at once. Hold it for the same
   * press flash the button shows, so the two ways out look the same.
   */
  onCancel(event: Event): void {
    event.preventDefault();
    this.dismiss();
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
