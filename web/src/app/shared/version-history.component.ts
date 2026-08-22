import { Component, input } from "@angular/core";
import { VersionEntry } from "../models";

@Component({
  selector: "kb-version-history",
  template: `
    @if (versions().length) {
      <section class="card">
        <h2>{{ title() }}</h2>
        <ul>
          @for (entry of versions(); track entry.publishedAt) {
            <li>
              {{ entry.version || "unversioned" }} · {{ entry.publishedAt }}
            </li>
          }
        </ul>
      </section>
    }
  `,
})
export class VersionHistoryComponent {
  readonly title = input("Version history");
  readonly versions = input.required<VersionEntry[]>();
}
