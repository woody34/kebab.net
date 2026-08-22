import { Component, computed, input } from "@angular/core";
import { parseMarkdown } from "./safe-markdown";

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
            <section class="player">
              <video
                #player
                [src]="block.src"
                controls
                [attr.aria-label]="'Walkthrough'"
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
              @if (block.caption) {
                <p>{{ block.caption }}</p>
              }
              @for (chapter of block.chapters; track chapter.label) {
                <button
                  class="ghost"
                  type="button"
                  (click)="seek(player, chapter.startSec)"
                >
                  {{ chapter.label }}
                </button>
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
  readonly markdown = input<string | null | undefined>("");
  readonly blocks = computed(() => parseMarkdown(this.markdown() ?? ""));

  seek(video: HTMLVideoElement, startSec: number): void {
    video.currentTime = startSec;
    void video.play();
  }
}
