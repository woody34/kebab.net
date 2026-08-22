import { Component, Input } from "@angular/core";
import { NgFor, NgIf, NgSwitch, NgSwitchCase } from "@angular/common";

interface Block {
  kind: "html" | "video" | "notification" | "standards";
  html?: string;
  payload?: Record<string, unknown>;
}

@Component({
  selector: "kb-article-body",
  standalone: true,
  imports: [NgFor, NgIf, NgSwitch, NgSwitchCase],
  template: `
    <article class="markdown">
      <ng-container *ngFor="let block of blocks">
        <ng-container [ngSwitch]="block.kind">
          <div *ngSwitchCase="'html'" [innerHTML]="block.html"></div>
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
              {{ block.payload?.["caption"] }}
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
            <strong>{{ block.payload?.["channel"] }}</strong>
            <p>
              {{ block.payload?.["subject"] || block.payload?.["templateId"] }}
            </p>
            <p>Recipient: {{ block.payload?.["recipientRole"] }}</p>
          </aside>
          <aside *ngSwitchCase="'standards'" class="citation">
            <p>{{ block.payload?.["scope"] }} citations</p>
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
  blocks: Block[] = [];

  @Input() set markdown(value: string | null | undefined) {
    this.blocks = parseMarkdown(value ?? "");
  }

  src(block: Block): string {
    return String(block.payload?.["src"] ?? "");
  }

  captions(
    block: Block,
  ): { src: string; language: string; label: string } | null {
    const captions = block.payload?.["captions"] as
      { src: string; language: string; label: string } | undefined;
    return captions ?? null;
  }

  chapters(block: Block): { label: string; startSec: number }[] {
    return (
      (block.payload?.["chapters"] as { label: string; startSec: number }[]) ??
      []
    );
  }

  citations(block: Block): { ref: string; claim: string }[] {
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

function parseMarkdown(source: string): Block[] {
  const blocks: Block[] = [];
  const fence =
    /```(clio-video|clio-notification|clio-standards)\n([\s\S]*?)```/g;
  let cursor = 0;
  let match: RegExpExecArray | null;
  while ((match = fence.exec(source))) {
    if (match.index > cursor) {
      blocks.push({
        kind: "html",
        html: renderSafe(source.slice(cursor, match.index)),
      });
    }
    const language = match[1];
    const payload = JSON.parse(match[2]) as Record<string, unknown>;
    blocks.push({
      kind:
        language === "clio-video"
          ? "video"
          : language === "clio-notification"
            ? "notification"
            : "standards",
      payload,
    });
    cursor = match.index + match[0].length;
  }
  if (cursor < source.length) {
    blocks.push({ kind: "html", html: renderSafe(source.slice(cursor)) });
  }
  return blocks;
}

function renderSafe(markdown: string): string {
  const escaped = markdown
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
  return escaped
    .replace(/^### (.+)$/gm, "<h3>$1</h3>")
    .replace(/^## (.+)$/gm, "<h2>$1</h2>")
    .replace(/^# (.+)$/gm, "<h1>$1</h1>")
    .replace(/^> (.+)$/gm, "<blockquote>$1</blockquote>")
    .replace(/!\[([^\]]*)\]\(([^)]+)\)/g, '<img alt="$1" src="$2" />')
    .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
    .replace(/\n\n/g, "</p><p>")
    .replace(/^(?!<h|<b|<i|<p|<img)/, "<p>")
    .concat("</p>");
}
