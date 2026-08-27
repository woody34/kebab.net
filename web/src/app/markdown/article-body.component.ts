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
import { seekWalkthroughFromChapter } from "./seek-walkthrough";
import { TenantStore } from "../tenant";

@Component({
  selector: "kb-article-body",
  template: `
    <article class="markdown">
      @for (block of blocks(); track $index) {
        @switch (block.kind) {
          @case ("html") {
            <div [innerHTML]="block.html"></div>
          }
          @case ("video") {
            <section class="walkthrough">
              <div class="player">
                <div class="banner-dots player-dots" aria-hidden="true"></div>
                <span class="player-mark">{{
                  tenant.config()?.logoText ?? "Knowledge Base"
                }}</span>
                <video
                  [src]="block.src"
                  controls
                  preload="metadata"
                  [attr.aria-label]="'Walkthrough'"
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
                @if (mediaFailed()) {
                  <p class="error">Walkthrough could not be loaded.</p>
                }
              </div>
              @if (block.caption) {
                <p>{{ block.caption }}</p>
              }
              @if (block.chapters.length) {
                <div class="chapters">
                  @for (chapter of block.chapters; track chapter.label) {
                    <button
                      type="button"
                      (click)="jumpToChapter($event, chapter.startSec)"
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
  `,
})
export class ArticleBodyComponent {
  readonly tenant = inject(TenantStore);
  readonly markdown = input<string | null | undefined>("");
  readonly blocks = computed(() => parseMarkdown(this.markdown() ?? ""));
  readonly mediaFailed = signal(false);

  constructor() {
    effect(() => {
      this.markdown();
      untracked(() => this.mediaFailed.set(false));
    });
  }

  jumpToChapter(event: Event, startSec: number): void {
    seekWalkthroughFromChapter(event, startSec);
  }
}
