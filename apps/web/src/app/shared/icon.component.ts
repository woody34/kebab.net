import { Component, computed, input } from "@angular/core";

/** Stroked glyphs on a 24-unit grid; each is one or more path data strings. */
const GLYPHS = {
  /** Right-pointing chevron; rotate with CSS for open/close states. */
  chevron: { paths: ["M9 6l6 6-6 6"], stroke: 2.4 },
  "chevron-down": { paths: ["M6 9l6 6 6-6"], stroke: 2.4 },
  back: { paths: ["M15 5l-7 7 7 7"], stroke: 2.4 },
  check: { paths: ["M5 12.5l4.5 4.5L19 7.5"], stroke: 2.6 },
  close: { paths: ["M6 6l12 12M18 6L6 18"], stroke: 2.8 },
  search: {
    paths: ["M18 11a7 7 0 1 1-14 0a7 7 0 1 1 14 0", "M20 20l-3.5-3.5"],
    stroke: 2.2,
  },
} as const;

export type IconName = keyof typeof GLYPHS;

/**
 * The small line icons that recur across pages. Animated, one-off artwork
 * (the bell, the theme toggle, the article actions) stays inline where its
 * CSS lives; this is for the plain glyphs that were being copied by hand.
 *
 * The host stays inline-flex so the icon sits on the text baseline, and the
 * <svg> is a descendant so existing `... svg` selectors keep matching.
 */
@Component({
  selector: "kb-icon",
  host: { "[style.--kb-icon-size.px]": "size()" },
  template: `
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      stroke-linecap="round"
      stroke-linejoin="round"
      [attr.width]="size()"
      [attr.height]="size()"
      [attr.stroke-width]="strokeWidth()"
    >
      @for (d of glyph().paths; track $index) {
        <path [attr.d]="d" />
      }
    </svg>
  `,
})
export class IconComponent {
  readonly name = input.required<IconName>();
  readonly size = input(16);
  /** Override the glyph's own stroke width. */
  readonly stroke = input<number | null>(null);

  readonly glyph = computed(() => GLYPHS[this.name()]);
  readonly strokeWidth = computed(() => this.stroke() ?? this.glyph().stroke);
}
