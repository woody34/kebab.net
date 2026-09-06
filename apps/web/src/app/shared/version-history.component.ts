import { Component, input, signal } from "@angular/core";
import { formatWhen, VersionEntry } from "../models";

@Component({
  selector: "kb-version-history",
  template: `
    @if (versions().length) {
      <div class="fold-card glass flat">
        <button
          type="button"
          class="fold-btn"
          [attr.aria-expanded]="open()"
          (click)="open.set(!open())"
        >
          <svg
            aria-hidden="true"
            viewBox="0 0 20 20"
            fill="none"
            width="13"
            height="13"
          >
            <path
              d="m7.5 15 5-5-5-5"
              stroke="currentColor"
              stroke-width="1.8"
              stroke-linecap="round"
              stroke-linejoin="round"
            />
          </svg>
          <span>{{ title() }}</span>
          <small>{{ versions().length }} versions</small>
        </button>
        @if (open()) {
          <div class="fold-body">
            @for (
              entry of versions();
              track entry.publishedAt + (entry.version ?? "")
            ) {
              <div class="version-row">
                <span>{{ entry.version || "unversioned" }}</span>
                <span class="page-lede"
                  >published {{ formatWhen(entry.publishedAt) }}</span
                >
                @if (entry.current) {
                  <span class="chip">Current</span>
                }
              </div>
            }
          </div>
        }
      </div>
    }
  `,
})
export class VersionHistoryComponent {
  readonly formatWhen = formatWhen;
  readonly title = input("Version history");
  readonly versions = input.required<VersionEntry[]>();
  readonly open = signal(false);
}
