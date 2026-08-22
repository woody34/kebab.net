import { Component, Input } from "@angular/core";
import { NgFor, NgIf, NgSwitch, NgSwitchCase } from "@angular/common";
import { ArticleBlock, parseMarkdown } from "./safe-markdown";

@Component({
  selector: "kb-article-body",
  standalone: true,
  imports: [NgFor, NgIf, NgSwitch, NgSwitchCase],
  template: `
    <article class="markdown">
      <ng-container *ngFor="let block of blocks">
        <ng-container [ngSwitch]="block.kind">
          <div *ngSwitchCase="'html'" [innerHTML]="html(block)"></div>
          <section *ngSwitchCase="'video'" class="player">
            <video
              [src]="src(block)"
              controls
              [attr.aria-label]="'Walkthrough'"
            >
              <track
                *ngIf="captions(block) as track"
                kind="captions"
                [src]="track.src"
                [srclang]="track.language"
                [label]="track.label"
                default
              />
            </video>
            <p *ngIf="block.payload?.['caption']">
              {{ field(block, "caption") }}
            </p>
            <button
              *ngFor="let chapter of chapters(block)"
              class="ghost"
              type="button"
              (click)="seek(src(block), chapter.startSec)"
            >
              {{ chapter.label }}
            </button>
          </section>
          <aside *ngSwitchCase="'notification'" class="callout">
            <strong>{{ field(block, "channel") }}</strong>
            <p>
              {{ field(block, "subject") || field(block, "templateId") }}
            </p>
            <p>Recipient: {{ field(block, "recipientRole") }}</p>
          </aside>
          <aside *ngSwitchCase="'standards'" class="citation">
            <p>{{ field(block, "scope") }} citations</p>
            <ul>
              <li *ngFor="let citation of citations(block)">
                {{ citation.ref }} — {{ citation.claim }}
              </li>
            </ul>
          </aside>
        </ng-container>
      </ng-container>
    </article>
  `,
})
export class ArticleBodyComponent {
  blocks: ArticleBlock[] = [];

  @Input() set markdown(value: string | null | undefined) {
    this.blocks = parseMarkdown(value ?? "");
  }

  html(block: ArticleBlock): string {
    return block.html ?? "";
  }

  field(block: ArticleBlock, name: string): string {
    return String(block.payload?.[name] ?? "");
  }

  src(block: ArticleBlock): string {
    return this.field(block, "src");
  }

  captions(
    block: ArticleBlock,
  ): { src: string; language: string; label: string } | null {
    return (
      (block.payload?.["captions"] as
        { src: string; language: string; label: string } | undefined) ?? null
    );
  }

  chapters(block: ArticleBlock): { label: string; startSec: number }[] {
    return (
      (block.payload?.["chapters"] as { label: string; startSec: number }[]) ??
      []
    );
  }

  citations(block: ArticleBlock): { ref: string; claim: string }[] {
    return (
      (block.payload?.["citations"] as { ref: string; claim: string }[]) ?? []
    );
  }

  seek(src: string, startSec: number): void {
    const video = document.querySelector<HTMLVideoElement>(
      `video[src="${src}"]`,
    );
    if (video) {
      video.currentTime = startSec;
      void video.play();
    }
  }
}
