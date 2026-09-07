import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { Router } from "@angular/router";
import { parseMarkdown } from "./safe-markdown";
import type { ImageSize, VideoBlock } from "./safe-markdown";
import { ArticleImageSize } from "../models";
import { TenantStore } from "../tenant.service";
import {
  ImagePreviewRequest,
  MarkdownMediaDirective,
} from "./markdown-media.directive";
import { ImagePreviewComponent } from "./image-preview.component";

/** The dialog's content: one screenshot, or the walkthrough card. */
type PreviewState =
  | { kind: "image"; request: ImagePreviewRequest }
  | { kind: "video"; block: VideoBlock; startAt: number | null };

@Component({
  selector: "kb-article-body",
  imports: [MarkdownMediaDirective, ImagePreviewComponent],
  template: `
    <article class="markdown" kbMarkdownMedia (preview)="openPreview($event)">
      @for (block of blocks(); track $index; let blockIndex = $index) {
        @switch (block.kind) {
          @case ("html") {
            <div [innerHTML]="block.html"></div>
          }
          @case ("video") {
            <!-- The card is the poster. Play (or a chapter) opens it in the
                 preview frame, which grows out of this section. -->
            <section
              class="walkthrough glass"
              aria-label="Walkthrough video"
              [attr.data-src]="block.src"
            >
              <div class="player">
                <video
                  [src]="block.src"
                  preload="metadata"
                  playsinline
                  tabindex="-1"
                  [attr.aria-label]="videoLabel(block.caption)"
                  (error)="mediaFailed.set(true)"
                ></video>
                @if (!mediaFailed()) {
                  <button
                    type="button"
                    class="player-cover"
                    (click)="openVideo(blockIndex, null)"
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
                } @else {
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
                      (click)="openVideo(blockIndex, chapter.startSec)"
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
                  <li>{{ citation.ref }}: {{ citation.claim }}</li>
                }
              </ul>
            </aside>
          }
        }
      }
    </article>
    @if (preview(); as preview) {
      @if (preview.kind === "video") {
        <kb-image-preview
          [video]="preview.block"
          [startAt]="preview.startAt"
          (progress)="remember(preview.block.src, $event)"
          (closed)="closePreview()"
        />
      } @else {
        <kb-image-preview
          [src]="preview.request.src"
          [alt]="preview.request.alt"
          [placeholder]="preview.request.placeholder"
          (closed)="closePreview()"
        />
      }
    }
  `,
})
export class ArticleBodyComponent {
  readonly tenant = inject(TenantStore);
  private readonly router = inject(Router);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly markdown = input<string | null | undefined>("");
  /**
   * The screenshot open at full size, as the `?view=` query param carries
   * it. Living in the URL makes the open state shareable and lets the back
   * button close it, and each change is a router navigation, so the small
   * image and the full-size one morph into each other as a view transition.
   */
  readonly view = input<string | null | undefined>(null);
  private lastView: string | null = null;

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
  /** What the reader asked to see full size: a screenshot or the walkthrough. */
  readonly preview = signal<PreviewState | null>(null);
  /** Chapter start handed to the frame when a chapter was the way in. */
  private pendingStart: number | null = null;
  /**
   * How far each walkthrough has been watched, by source, so closing and
   * reopening the frame carries on rather than starting over. A watch that
   * ran to the end is forgotten so the next press starts fresh.
   */
  private readonly positions = new Map<string, number>();

  constructor() {
    effect(() => {
      this.markdown();
      untracked(() => {
        this.mediaFailed.set(false);
        this.positions.clear();
      });
    });
    effect(() => {
      const src = this.view() || null;
      untracked(() => this.syncPreview(src));
    });
  }

  /**
   * Mirror the URL into the dialog. The transition name may sit on exactly
   * one element per state: the thumbnail while the dialog is closed, the
   * dialog's stage while it is open. So the thumbnail is unnamed as the
   * dialog mounts, and named again as it leaves so the picture flies back.
   */
  private syncPreview(src: string | null): void {
    if (src) {
      const clip = this.videoBlock(src);
      const image = clip ? null : this.thumbnail(src);
      this.clearThumbnailNames();
      this.preview.set(
        clip
          ? { kind: "video", block: clip, startAt: this.pendingStart }
          : {
              kind: "image",
              request: {
                src,
                alt: image?.alt ?? "",
                placeholder: image?.currentSrc || image?.src || src,
              },
            },
      );
      this.pendingStart = null;
      this.lastView = src;
      return;
    }
    this.preview.set(null);
    const media = this.lastView ? this.media(this.lastView) : null;
    const resume = this.lastView ? this.positions.get(this.lastView) : null;
    this.lastView = null;
    const poster = media?.querySelector("video");
    if (poster && resume) {
      // The card shows the frame the reader left on, not the opening one.
      poster.currentTime = resume;
    }
    if (media) {
      media.style.viewTransitionName = "preview-image";
      setTimeout(() => {
        media.style.viewTransitionName = "";
      }, 600);
    }
  }

  private videoBlock(src: string): VideoBlock | null {
    return (
      this.blocks().find(
        (block): block is VideoBlock =>
          block.kind === "video" && block.src === src,
      ) ?? null
    );
  }

  /** The inline element a `?view=` value grows out of: thumbnail or card. */
  private media(src: string): HTMLElement | null {
    return this.thumbnail(src) ?? this.walkthrough(src);
  }

  private walkthrough(src: string): HTMLElement | null {
    for (const section of this.host.nativeElement.querySelectorAll<HTMLElement>(
      "section.walkthrough",
    )) {
      if (section.dataset["src"] === src) {
        return section;
      }
    }
    return null;
  }

  private thumbnail(src: string): HTMLImageElement | null {
    const buttons =
      this.host.nativeElement.querySelectorAll<HTMLElement>("button.img-zoom");
    for (const button of buttons) {
      if (button.dataset["full"] === src) {
        return button.querySelector("img");
      }
    }
    return null;
  }

  private clearThumbnailNames(): void {
    for (const media of this.host.nativeElement.querySelectorAll<HTMLElement>(
      "button.img-zoom img, section.walkthrough",
    )) {
      media.style.viewTransitionName = "";
    }
  }

  /**
   * Change only `?view=` on the current URL. The router treats any
   * navigation as a new page and scrolls to the top; the reader has not
   * moved, so the scroll position is put back once the router is done.
   */
  private async navigateView(
    view: string | null,
    replaceUrl: boolean,
  ): Promise<void> {
    const tree = this.router.parseUrl(this.router.url);
    const { view: _drop, ...rest } = tree.queryParams;
    tree.queryParams = view ? { ...rest, view } : rest;
    const top = window.scrollY;
    const restore = (): void => window.scrollTo({ top, behavior: "instant" });
    await this.router.navigateByUrl(tree, { replaceUrl });
    restore();
    requestAnimationFrame(() => {
      restore();
      requestAnimationFrame(restore);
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

  /** Name the clicked thumbnail so the old snapshot carries it, then open. */
  openPreview(request: ImagePreviewRequest): void {
    this.clearThumbnailNames();
    const image = this.thumbnail(request.src);
    if (image) {
      image.style.viewTransitionName = "preview-image";
    }
    void this.navigateView(request.src, false);
  }

  closePreview(): void {
    if (this.view()) {
      void this.navigateView(null, true);
    }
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

  /**
   * Play, or a chapter: the card is named so its snapshot carries into the
   * frame, then the URL says which walkthrough is open, as it does for a
   * screenshot. The frame starts playback itself.
   */
  openVideo(index: number, startAt: number | null): void {
    const block = this.blocks()[index];
    if (block?.kind !== "video") {
      return;
    }
    this.clearThumbnailNames();
    const section = this.walkthrough(block.src);
    if (section) {
      section.style.viewTransitionName = "preview-image";
    }
    this.pendingStart = startAt ?? this.positions.get(block.src) ?? null;
    void this.navigateView(block.src, false);
  }

  /** Playback position reported by the frame; zero once the video ended. */
  remember(src: string, seconds: number): void {
    if (seconds > 0.5) {
      this.positions.set(src, seconds);
    } else {
      this.positions.delete(src);
    }
  }
}
