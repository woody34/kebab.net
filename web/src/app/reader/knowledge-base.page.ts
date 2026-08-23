import { Component, computed, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { ArticlesStore } from "../articles";
import { ApiService } from "../api";
import { ArticleSummary } from "../models";
import { SideNavComponent } from "./side-nav.component";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TenantStore } from "../tenant";

@Component({
  selector: "kb-knowledge-base",
  imports: [RouterLink, SideNavComponent, StatusBlockComponent],
  template: `
    <div class="kb-layout" [class.solo]="!tenant.copy().showSideNav">
      @if (tenant.copy().showSideNav) {
        <kb-side-nav />
      }
      <main>
        <h1 class="page-title">{{ tenant.copy().knowledgeBaseTitle }}</h1>
        <p class="page-lede">
          {{ tenant.copy().knowledgeBaseLede }}
        </p>
        <div class="segmented" role="tablist" aria-label="Article filter">
          <button
            type="button"
            role="tab"
            [class.active]="filter() === 'all'"
            [attr.aria-selected]="filter() === 'all'"
            (click)="filter.set('all')"
          >
            All
          </button>
          @if (tenant.copy().showSaved) {
            <button
              type="button"
              role="tab"
              [class.active]="filter() === 'saved'"
              [attr.aria-selected]="filter() === 'saved'"
              [disabled]="savedBusy()"
              (click)="showSaved()"
            >
              {{ savedBusy() ? "Loading…" : "Saved" }}
            </button>
          }
        </div>
        @switch (listing()) {
          @case ("loading") {
            <div class="stack">
              <kb-status
                kind="loading"
                layout="list"
                title="Loading articles"
              />
            </div>
          }
          @case ("error") {
            <p class="error">{{ store.error() }}</p>
          }
          @case ("empty-saved") {
            <kb-status
              kind="empty"
              title="No saved articles"
              lede="Open an article and choose Save to keep it on this list."
            />
          }
          @case ("empty") {
            <kb-status
              kind="empty"
              title="No published articles"
              lede="Approved how-tos appear here after an admin publishes them."
            />
          }
          @case ("ready") {
            <div class="stack">
              @for (group of groups(); track group.category) {
                <section>
                  <h2 class="group-label">{{ group.category }}</h2>
                  <div class="list-card">
                    @for (article of group.articles; track article.slug) {
                      <a
                        class="list-row"
                        [routerLink]="['/articles', article.slug]"
                      >
                        <span>
                          {{ article.title }}
                          @if (article.stale && tenant.copy().showStale) {
                            <span class="chip stale">Stale</span>
                          }
                        </span>
                        <svg
                          aria-hidden="true"
                          viewBox="0 0 20 20"
                          fill="none"
                          width="15"
                          height="15"
                        >
                          <path
                            d="m7.5 15 5-5-5-5"
                            stroke="#888a8b"
                            stroke-width="1.5"
                            stroke-linecap="round"
                            stroke-linejoin="round"
                          />
                        </svg>
                      </a>
                    }
                  </div>
                </section>
              }
            </div>
          }
        }
      </main>
    </div>
  `,
})
export class KnowledgeBasePage {
  readonly tenant = inject(TenantStore);
  readonly store = inject(ArticlesStore);
  private readonly api = inject(ApiService);
  readonly filter = signal<"all" | "saved">("all");
  readonly saved = signal<Set<string>>(new Set());
  readonly savedBusy = signal(false);

  readonly groups = computed(() => {
    const saved = this.saved();
    const source =
      this.filter() === "saved"
        ? this.store.articles().filter((article) => saved.has(article.slug))
        : this.store.articles();
    const map = new Map<string, ArticleSummary[]>();
    for (const article of source) {
      const list = map.get(article.category) ?? [];
      list.push(article);
      map.set(article.category, list);
    }
    return [...map.entries()]
      .sort(([left], [right]) => left.localeCompare(right))
      .map(([category, articles]) => ({ category, articles }));
  });

  readonly listing = computed(() => {
    if (this.store.loading() || this.savedBusy()) {
      return "loading";
    }
    if (this.store.error()) {
      return "error";
    }
    if (this.groups().length === 0) {
      return this.filter() === "saved" ? "empty-saved" : "empty";
    }
    return "ready";
  });

  async showSaved(): Promise<void> {
    this.filter.set("saved");
    this.savedBusy.set(true);
    try {
      const bookmarks =
        await this.api.get<{ slug: string }[]>("/api/me/bookmarks");
      this.saved.set(new Set(bookmarks.map((item) => item.slug)));
    } catch {
      this.saved.set(new Set());
    } finally {
      this.savedBusy.set(false);
    }
  }
}
