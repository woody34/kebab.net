import { Component, inject } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ArticlesStore } from "../articles";
import { relativeWhen } from "../models";

@Component({
  selector: "kb-trust",
  imports: [RouterLink],
  template: `
    <main class="narrow">
      <h1 class="page-title">Trust</h1>
      <p class="page-lede">
        Freshness comes from the generating test, not a calendar. A published
        article is stale the moment that check fails.
      </p>
      @if (store.error()) {
        <p class="error">{{ store.error() }}</p>
      }
      <div class="list-card" style="margin-top: 20px">
        @for (article of store.articles(); track article.slug) {
          <a class="list-row" [routerLink]="['/articles', article.slug]">
            <span>
              {{ article.title }}
              <span class="meta">
                {{ article.category }}
                @if (article.publishedAt) {
                  · published {{ relativeWhen(article.publishedAt) }}
                }
                @if (article.version) {
                  · v{{ article.version }}
                }
              </span>
            </span>
            <span
              class="chip"
              [class.stale]="article.stale"
              [class.ok]="!article.stale"
            >
              {{ article.stale ? "Stale" : "Current" }}
            </span>
          </a>
        }
        @if (store.articles().length === 0) {
          <p class="empty">No published articles to verify yet.</p>
        }
      </div>
    </main>
  `,
})
export class TrustPage {
  readonly store = inject(ArticlesStore);
  readonly relativeWhen = relativeWhen;
}
