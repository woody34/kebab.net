import { Component, booleanAttribute, input } from "@angular/core";

/**
 * Loading placeholder shaped like a published article: title, meta chips,
 * byline, then headings, paragraphs, and step screenshots. `bodyOnly` skips
 * the header when the page already knows the title from the listing.
 */
@Component({
  selector: "kb-article-skeleton",
  template: `
    <div
      class="article-skeleton"
      role="status"
      aria-live="polite"
      aria-busy="true"
    >
      <span class="sr-only">{{ title() }}</span>
      @if (!bodyOnly()) {
        <div class="skel skel-crumb"></div>
        <div class="skel skel-title"></div>
        <div class="skel skel-title short"></div>
        <div class="skel-row">
          <span class="skel skel-chip"></span>
          <span class="skel skel-chip"></span>
          <span class="skel skel-chip wide"></span>
        </div>
        <div class="skel-card glass flat">
          <span class="skel skel-avatar"></span>
          <span class="skel-stack">
            <span class="skel skel-p" style="width: 46%"></span>
            <span class="skel skel-p thin" style="width: 22%"></span>
          </span>
        </div>
        <div class="skel-card glass flat slim">
          <span class="skel skel-p" style="width: 34%"></span>
        </div>
      }
      <div class="skel-body">
        <div class="skel skel-h2" style="width: 28%"></div>
        <div class="skel skel-p" style="width: 92%"></div>
        <div class="skel skel-p" style="width: 78%"></div>
        <div class="skel skel-h2" style="width: 34%"></div>
        <div class="skel skel-p" style="width: 70%"></div>
        <div class="skel skel-p" style="width: 62%"></div>
        <div class="skel skel-h2" style="width: 20%"></div>
        <div class="skel skel-h3" style="width: 48%"></div>
        <div class="skel skel-p" style="width: 86%"></div>
        <div class="skel skel-img"></div>
        <div class="skel skel-h3" style="width: 54%"></div>
        <div class="skel skel-p" style="width: 80%"></div>
        <div class="skel skel-img"></div>
      </div>
    </div>
  `,
})
export class ArticleSkeletonComponent {
  readonly title = input("Loading article");
  readonly bodyOnly = input(false, { transform: booleanAttribute });
}
