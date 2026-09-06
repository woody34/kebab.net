import {
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { parseMarkdown } from "./safe-markdown";
import type { ImageSize } from "./safe-markdown";
import { ArticleImageSize } from "../models";
import { seekWalkthroughFromChapter } from "./seek-walkthrough";
import { TenantStore } from "../tenant";
import {
  ImagePreviewRequest,
  MarkdownMediaDirective,
} from "./markdown-media.directive";
import { ImagePreviewComponent } from "./image-preview.component";

@Component({
  selector: "kb-article-body",
  imports: [MarkdownMediaDirective, ImagePreviewComponent],
  template: `
    <article class="markdown" kbMarkdownMedia (preview)="openPreview($event)">
      @for (block of blocks(); track $index) {
        @switch (block.kind) {
          @case ("html") {
            <div [innerHTML]="block.html"></div>
          }
          @case ("video") {
            <section class="walkthrough glass" aria-label="Walkthrough video">
              <div class="player" [class.started]="isStarted($index)">
                <video
                  [src]="block.src"
                  [controls]="isStarted($index)"
                  preload="metadata"
                  playsinline
                  [attr.aria-label]="videoLabel(block.caption)"
                  (play)="markStarted($index)"
                  (error)="mediaFailed.set(true)"
                >
                  @if (block.captions; as track) {
                    <track
                      kind="captions"
                      [src]="track.src"
                      [srclang]="track.language"
                      [label]="track.label"
                      default
                    />
                  }
                </video>
                @if (!isStarted($index) && !mediaFailed()) {
                  <button
                    type="button"
                    class="player-cover"
                    (click)="start($event, $index)"
                  >
                    <span class="player-mark">{{
                      tenant.config()?.logoText ?? "Knowledge Base"
                    }}</span>
                    <span class="play-btn glass2" aria-hidden="true">
                      <svg
                        width="26"
                        height="26"
                        viewBox="0 0 24 24"
                        fill="currentColor"
                      >
                        <path
                          d="M8 5.5v13a1 1 0 0 0 1.53.85l10-6.5a1 1 0 0 0 0-1.7l-10-6.5A1 1 0 0 0 8 5.5z"
                        />
                      </svg>
                    </span>
                    <!--
                      No aria-label here on purpose. A voice-control user says
                      the words they can see, and this button shows three of
                      them: the logo mark, "Watch the walkthrough", and the
                      chapter hint. An aria-label would replace all of that with
                      one phrase they never read (WCAG 2.5.3), so the name is
                      built from the content instead, with the caption added
                      for screen readers who need to know which walkthrough.
                    -->
                    <span class="player-hint">
                      <strong>Watch the walkthrough</strong>
                      @if (hint(block); as hint) {
                        <small>{{ hint }}</small>
                      }
                    </span>
                    @if (block.caption) {
                      <span class="sr-only">{{ block.caption }}</span>
                    }
                  </button>
                }
                @if (mediaFailed()) {
                  <div class="player-cover static">
                    <p class="error">Walkthrough could not be loaded.</p>
                  </div>
                }
              </div>
              @if (block.caption) {
                <p class="player-caption">{{ block.caption }}</p>
              }
              @if (block.chapters.length) {
                <div class="chapters" role="group" aria-label="Chapters">
                  @for (chapter of block.chapters; track chapter.label) {
                    <button
                      type="button"
                      (click)="jumpToChapter($event, chapter.startSec, $index)"
                    >
                      {{ chapter.label }}
                    </button>
                  }
                </div>
              }
            </section>
          }
          @case ("notification") {
            <aside class="callout">
              <strong>{{ block.channel }}</strong>
              <p>{{ block.message }}</p>
              <p>Recipient: {{ block.recipient }}</p>
            </aside>
          }
          @case ("missing-media") {
            <p
              class="missing-media glass flat"
              role="img"
              [attr.aria-label]="missingLabel(block.label)"
            >
              <span aria-hidden="true">Screenshot not available</span>
              @if (block.label) {
                <small aria-hidden="true">{{ block.label }}</small>
              }
            </p>
          }
          @case ("standards") {
            <aside class="citation">
              <p>{{ block.scope }} citations</p>
              <ul>
                @for (citation of block.citations; track citation.ref) {
                  <li>{{ citation.ref }} — {{ citation.claim }}</li>
                }
              </ul>
            </aside>
          }
        }
      }
    </article>
    @if (preview(); as preview) {
      <kb-image-preview
        [src]="preview.src"
        [alt]="preview.alt"
        [placeholder]="preview.placeholder"
        (closed)="closePreview()"
      />
    }
  `,
})
export class ArticleBodyComponent {
  readonly tenant = inject(TenantStore);
  readonly markdown = input<string | null | undefined>("");

  /**
   * Intrinsic image sizes that came down with the record. Without them the
   * body still renders; images just cannot reserve their box in advance.
   */
  readonly images = input<readonly ArticleImageSize[] | null | undefined>(null);

  private readonly imageSizes = computed<ReadonlyMap<string, ImageSize>>(
    () =>
      new Map(
        (this.images() ?? []).map((image) => [
          image.url,
          { width: image.width, height: image.height },
        ]),
      ),
  );

  readonly blocks = computed(() =>
    parseMarkdown(this.markdown() ?? "", { images: this.imageSizes() }),
  );
  readonly mediaFailed = signal(false);
  /** The screenshot a reader asked to see at full resolution, if any. */
  readonly preview = signal<
    (ImagePreviewRequest & { placeholder: string }) | null
  >(null);
  /** Block indexes whose video has been started; the glass cover is gone. */
  readonly started = signal<ReadonlySet<number>>(new Set());

  constructor() {
    effect(() => {
      this.markdown();
      untracked(() => {
        this.mediaFailed.set(false);
        this.started.set(new Set());
        this.preview.set(null);
      });
    });
  }

  hint(block: {
    chapters: { label: string }[];
    captions: { src: string } | null;
  }): string {
    const parts: string[] = [];
    if (block.chapters.length) {
      const n = block.chapters.length;
      parts.push(`${n} ${n === 1 ? "chapter" : "chapters"}`);
    }
    if (block.captions) {
      parts.push("Captions");
    }
    return parts.join(" · ");
  }

  /**
   * A control named only "Walkthrough" tells a screen-reader user nothing
   * about which walkthrough they are on; the block's own caption does.
   */
  videoLabel(caption: string | null | undefined): string {
    const text = (caption ?? "").trim();
    return text ? `Walkthrough: ${text}` : "Walkthrough";
  }

  /**
   * The derivative already on screen doubles as the preview's placeholder, so
   * the frame is never empty while several megabytes of original arrive.
   */
  openPreview(request: ImagePreviewRequest): void {
    this.preview.set({
      ...request,
      placeholder: `${request.src}?w=720&f=auto`,
    });
  }

  closePreview(): void {
    this.preview.set(null);
    // Focus is returned by the browser to the button that opened the dialog,
    // because the dialog is removed rather than the button being replaced.
  }

  /**
   * The placeholder is a single image-shaped element, so it announces once
   * with the step it stands in for rather than reading out two loose strings.
   */
  missingLabel(label: string): string {
    const text = (label ?? "").trim();
    return text
      ? `Screenshot not available: ${text}`
      : "Screenshot not available";
  }

  isStarted(index: number): boolean {
    return this.started().has(index);
  }

  markStarted(index: number): void {
    if (!this.started().has(index)) {
      this.started.update((set) => new Set(set).add(index));
    }
  }

  /**
   * Cover click: reveal the native controls and start playback. The cover is
   * removed in the same tick, so focus has to be handed to the player or a
   * keyboard user is dropped back at the top of the document.
   */
  start(event: Event, index: number): void {
    this.markStarted(index);
    const host = event.currentTarget;
    const video =
      host instanceof Element
        ? host.closest(".player")?.querySelector("video")
        : null;
    if (video instanceof HTMLVideoElement) {
      void video.play();
      setTimeout(() => video.focus());
    }
  }

  jumpToChapter(event: Event, startSec: number, index: number): void {
    this.markStarted(index);
    seekWalkthroughFromChapter(event, startSec);
  }
}
