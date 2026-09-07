import { Component, computed, input, signal } from "@angular/core";
import { ArticleImageSize } from "../models";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { StatusBlockComponent } from "../shared/status-block.component";
import {
  ReviewRegion,
  changedRegionCount,
  compareReviewBodies,
} from "./review-comparison";
import { IconComponent } from "../shared/icon.component";

@Component({
  selector: "kb-review-diff",
  imports: [ArticleBodyComponent, StatusBlockComponent, IconComponent],
  template: `
    @if (mode() === "full") {
      <div class="surface-card pad glass">
        @if (proposed()) {
          <kb-article-body [markdown]="proposed()!" [images]="images()" />
        } @else {
          <kb-status
            kind="empty"
            layout="list"
            title="No proposed revision"
            lede="This article does not have a draft waiting for review."
          />
        }
      </div>
    } @else {
      <p class="diff-summary">
        {{ summary() }}
      </p>
      <div class="diff-stack">
        @for (region of visible(); track region.id) {
          <section class="diff-region glass flat">
            <button
              type="button"
              class="diff-region-head"
              [attr.aria-expanded]="opened(region)"
              (click)="toggle(region)"
            >
              <kb-icon
                name="chevron"
                [size]="13"
                [stroke]="1.8"
                [class.turned]="opened(region)"
              />
              <h2>{{ region.heading }}</h2>
              @if (region.status !== "unchanged") {
                <span
                  class="chip"
                  [class.warn]="region.status === 'modified'"
                  [class.ok]="region.status === 'added'"
                  [class.stale]="region.status === 'removed'"
                >
                  {{ regionLabel(region.status) }}
                </span>
              }
            </button>
            @if (opened(region)) {
              <div class="split">
                <section>
                  <p class="eyebrow">
                    {{ publishedEyebrow() }}
                  </p>
                  @if (region.published) {
                    <kb-article-body
                      [markdown]="region.published"
                      [images]="images()"
                    />
                  } @else {
                    <p class="empty">No published revision yet.</p>
                  }
                </section>
                <section>
                  <p class="eyebrow">
                    {{ proposedEyebrow() }}
                  </p>
                  @if (region.proposed) {
                    <kb-article-body
                      [markdown]="region.proposed"
                      [images]="images()"
                    />
                  } @else {
                    <p class="empty">Removed in this proposal.</p>
                  }
                </section>
              </div>
            }
          </section>
        }
        @if (visible().length === 0) {
          <div class="glass status-card">
            <kb-status
              kind="empty"
              title="No sections to compare"
              lede="Turn off Changed sections only to see the full article, or wait for a proposal that edits the body."
            />
          </div>
        }
      </div>
    }
  `,
})
export class ReviewDiffComponent {
  readonly published = input<string | null | undefined>(null);
  readonly proposed = input<string | null | undefined>(null);
  readonly publishedVersion = input<string | null | undefined>(null);
  readonly proposedVersion = input<string | null | undefined>(null);
  readonly changedOnly = input(true);
  /** Passed through so both sides of the diff size their screenshots too. */
  readonly images = input<readonly ArticleImageSize[] | null | undefined>(null);
  readonly mode = input<"diff" | "full">("diff");

  private readonly toggled = signal<Record<string, boolean>>({});

  readonly regions = computed(() =>
    compareReviewBodies(this.published(), this.proposed()),
  );

  readonly visible = computed(() => {
    const regions = this.regions();
    return this.changedOnly()
      ? regions.filter((region) => region.status !== "unchanged")
      : regions;
  });

  readonly summary = computed(() => {
    const count = changedRegionCount(this.regions());
    const noun = count === 1 ? "section" : "sections";
    const published = this.publishedVersion();
    const vs = published ? ` compared with published v${published}` : "";
    return `${count} changed ${noun} in the proposed update${vs}.`;
  });

  readonly publishedEyebrow = computed(() => {
    const version = this.publishedVersion();
    return version ? `Published v${version}` : "Published";
  });

  readonly proposedEyebrow = computed(() => {
    const version = this.proposedVersion();
    return version ? `Proposed v${version}` : "Proposed";
  });

  /** Open state per region id: the reader's toggle, else open when changed. */
  readonly openState = computed<ReadonlyMap<string, boolean>>(() => {
    const toggled = this.toggled();
    return new Map(
      this.regions().map((region) => [
        region.id,
        toggled[region.id] ?? region.status !== "unchanged",
      ]),
    );
  });

  opened(region: ReviewRegion): boolean {
    return this.openState().get(region.id) ?? false;
  }

  toggle(region: ReviewRegion): void {
    const next = !this.opened(region);
    this.toggled.update((current) => ({ ...current, [region.id]: next }));
  }

  regionLabel(status: ReviewRegion["status"]): string {
    switch (status) {
      case "added":
        return "Added";
      case "removed":
        return "Removed";
      case "modified":
        return "Modified";
      case "unchanged":
        return "";
      default: {
        const _exhaustive: never = status;
        return _exhaustive;
      }
    }
  }
}
