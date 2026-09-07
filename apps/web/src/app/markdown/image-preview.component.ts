import {
  Component,
  DestroyRef,
  ElementRef,
  afterNextRender,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from "@angular/core";
import { KeyHintDirective } from "../shared/key-hint.directive";
import type { VideoBlock } from "./safe-markdown";
import { seekWalkthrough } from "./seek-walkthrough";

/** How long the close control shows its press before the dialog goes. */
const PRESS_MS = 180;

/**
 * Full-size view of an article's media: a screenshot, or the walkthrough
 * video with its caption and chapters. The page itself only ever loads a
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
      [attr.aria-label]="label()"
      (click)="onBackdrop($event)"
      (cancel)="onCancel($event)"
      (close)="onClose()"
    >
      <figure
        #frame
        class="preview-frame glass"
        [class.is-video]="video()"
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
        @if (video(); as clip) {
          <div class="preview-stage preview-video">
            <div class="player started">
              <video
                #player
                [src]="clip.src"
                controls
                playsinline
                preload="auto"
                [attr.aria-label]="label()"
                (timeupdate)="report()"
                (ended)="progress.emit(0)"
                (error)="failed.set(true)"
              >
                @if (clip.captions; as track) {
                  <track
                    kind="captions"
                    [src]="track.src"
                    [srclang]="track.language"
                    [label]="track.label"
                    default
                  />
                }
              </video>
            </div>
            @if (failed()) {
              <p class="preview-status error" role="status">
                This walkthrough could not be loaded.
              </p>
            }
          </div>
          @if (clip.caption) {
            <figcaption>{{ clip.caption }}</figcaption>
          }
          @if (clip.chapters.length) {
            <div class="chapters" role="group" aria-label="Chapters">
              @for (chapter of clip.chapters; track chapter.label) {
                <button type="button" (click)="seek(chapter.startSec)">
                  {{ chapter.label }}
                </button>
              }
            </div>
          }
        } @else {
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
        }
      </figure>
    </dialog>
  `,
})
export class ImagePreviewComponent {
  /** The widest derivative, fetched only because a reader asked to look. */
  readonly src = input("");
  readonly alt = input("");
  /** The already-downloaded derivative, shown blurred while the original loads. */
  readonly placeholder = input("");
  /** A walkthrough instead of a picture: the whole card opens, playing. */
  readonly video = input<VideoBlock | null>(null);
  /** Where playback starts, when a chapter was the way in. */
  readonly startAt = input<number | null>(null);
  readonly closed = output<void>();
  /** Seconds into the walkthrough, so the article can resume it later. */
  readonly progress = output<number>();

  readonly loaded = signal(false);
  readonly failed = signal(false);
  /** The close control lights up for a beat before the dialog leaves. */
  readonly pressed = signal(false);
  private closing = false;

  readonly label = computed(() => {
    const clip = this.video();
    if (clip) {
      return clip.caption ? `Walkthrough: ${clip.caption}` : "Walkthrough";
    }
    return this.alt() || "Full size image";
  });

  private readonly dialog =
    viewChild.required<ElementRef<HTMLDialogElement>>("dialog");
  private readonly frame = viewChild.required<ElementRef<HTMLElement>>("frame");
  private readonly player = viewChild<ElementRef<HTMLVideoElement>>("player");

  constructor() {
    afterNextRender(() => {
      this.dialog().nativeElement.showModal();
      const player = this.player()?.nativeElement;
      if (player) {
        // The reader pressed play; the card grows and playback begins in it.
        const start = this.startAt();
        if (start !== null) {
          seekWalkthrough(player, start);
        }
        player.play().catch(() => {
          // Autoplay refused: the controls are showing, so play is one tap.
        });
        player.focus({ preventScroll: true });
        return;
      }
      // Focus has to land somewhere or a keyboard user is left behind on the
      // article. The frame takes it silently; a Tab reaches Close, and the
      // button only shows its ring when reached that way.
      this.frame().nativeElement.focus({ preventScroll: true });
    });

    // The dialog closes when the component goes: after `closed` has been
    // handled and the URL no longer names the media, or on navigating away.
    // Closing returns focus to the control that opened it, and focusing
    // scrolls that control into view, so the scroll is put straight back;
    // the closing morph is already aimed at the card where it stood.
    inject(DestroyRef).onDestroy(() => {
      this.closing = true;
      const top = window.scrollY;
      this.dialog().nativeElement.close();
      window.scrollTo({ top, behavior: "instant" });
    });
  }

  report(): void {
    const player = this.player()?.nativeElement;
    if (player && !player.ended) {
      this.progress.emit(player.currentTime);
    }
  }

  /**
   * The dialog closed on its own (not through {@link dismiss}): tell the
   * article so the URL follows. Closing through dismiss, or on destroy,
   * has already done so.
   */
  onClose(): void {
    if (!this.closing) {
      this.closing = true;
      this.closed.emit();
    }
  }

  seek(startSec: number): void {
    const player = this.player()?.nativeElement;
    if (player) {
      seekWalkthrough(player, startSec);
    }
  }

  /**
   * Show the press on the close control, then ask the article to close. The
   * dialog itself stays open until the component is destroyed: the closing
   * navigation captures the frame first, so it has something to shrink back
   * into the card, and the dialog leaves with the DOM update.
   */
  dismiss(): void {
    if (this.closing) {
      return;
    }
    this.closing = true;
    this.pressed.set(true);
    setTimeout(() => {
      const player = this.player()?.nativeElement;
      if (player) {
        this.progress.emit(player.ended ? 0 : player.currentTime);
      }
      this.closed.emit();
    }, PRESS_MS);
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
