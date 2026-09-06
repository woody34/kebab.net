import {
  Component,
  ElementRef,
  HostListener,
  Injector,
  afterNextRender,
  computed,
  effect,
  inject,
  signal,
  viewChild,
} from "@angular/core";
import { Router } from "@angular/router";
import { ApiService, toastFailure } from "../api";
import { ArticlesStore, matchesQuery } from "../articles";
import { SKIP_VIEW_TRANSITION } from "../shared/view-transitions";
import { SearchOverlay } from "./search-overlay";
import { TenantStore } from "../tenant";
import { ToastStore } from "../shared/toast";
import { StatusBlockComponent } from "../shared/status-block.component";
import { runExclusive } from "../shared/busy";
import { KeyHintDirective } from "../shared/key-hint.directive";
import { AutoGrowDirective } from "../shared/auto-grow.directive";

type SearchMode = "results" | "request" | "sent";

@Component({
  selector: "kb-search-modal",
  imports: [AutoGrowDirective, StatusBlockComponent, KeyHintDirective],
  template: `
    @if (overlay.open()) {
      <div
        class="modal"
        [class.closing]="overlay.closing()"
        (click)="dismiss()"
      >
        <div
          #panel
          class="panel"
          role="dialog"
          aria-modal="true"
          aria-label="Search the knowledge base"
          (click)="$event.stopPropagation()"
        >
          <div class="search-head">
            <svg
              aria-hidden="true"
              viewBox="0 0 20 20"
              fill="none"
              width="18"
              height="18"
            >
              <path
                d="m17.5 17.5-3.5-3.5m1.667-4.167a5.833 5.833 0 1 1-11.667 0 5.833 5.833 0 0 1 11.667 0Z"
                stroke="#3a9ccc"
                stroke-width="1.5"
                stroke-linecap="round"
                stroke-linejoin="round"
              />
            </svg>
            <input
              #query
              [value]="term()"
              (input)="onTerm($event)"
              placeholder="Search articles…"
              role="combobox"
              aria-expanded="true"
              aria-controls="search-results"
              [attr.aria-activedescendant]="activeOptionId()"
              aria-label="Search articles"
              autocomplete="off"
            />
            <kbd kbKey="esc">esc</kbd>
          </div>
          <div
            id="search-results"
            class="search-results"
            role="listbox"
            aria-label="Search results"
          >
            @if (error()) {
              <p class="error">{{ error() }}</p>
            }
            @if (store.loading()) {
              <kb-status kind="loading" title="Loading articles" />
            } @else if (mode() === "sent") {
              <div class="request-sent">
                <p>Request sent</p>
                <p class="page-lede">
                  "{{ requestTopic() }}" is in the writing queue. You'll get a
                  notification when it's published.
                </p>
              </div>
            } @else if (mode() === "request") {
              <form class="request-box" (submit)="submitRequest($event)">
                <p>Request a new article</p>
                @if (confirmDiscard()) {
                  <div
                    class="request-confirm"
                    role="alertdialog"
                    aria-live="assertive"
                  >
                    <span>Discard this request?</span>
                    <span class="request-confirm-actions">
                      <button
                        type="button"
                        class="secondary"
                        (click)="keepEditing()"
                      >
                        Keep editing
                      </button>
                      <button
                        type="button"
                        class="deny"
                        (click)="discardRequest()"
                      >
                        Discard
                      </button>
                    </span>
                  </div>
                }
                <label class="field">
                  <span>What should it cover?</span>
                  <input
                    [value]="requestTopic()"
                    (input)="onRequestTopic($event)"
                    required
                  />
                </label>
                <label class="field">
                  <span>
                    Anything else that would help?
                    <em>(optional)</em>
                  </span>
                  <textarea
                    kbAutoGrow
                    rows="3"
                    placeholder="What were you trying to do when you searched?"
                    [value]="requestDetails()"
                    (input)="onRequestDetails($event)"
                  ></textarea>
                </label>
                <div class="request-actions">
                  <button
                    type="button"
                    class="secondary"
                    [disabled]="busy() !== null"
                    (click)="mode.set('results')"
                  >
                    Cancel
                  </button>
                  <button
                    type="submit"
                    class="primary"
                    [disabled]="busy() !== null"
                  >
                    {{
                      busy() === "request" ? "Submitting…" : "Submit request"
                    }}
                  </button>
                </div>
              </form>
            } @else if (matches().length === 0 && term().trim()) {
              <kb-status
                kind="empty"
                [title]="emptySearchTitle()"
                lede="Request a write-up and you'll be notified when it publishes."
              >
                <button type="button" class="primary" (click)="openRequest()">
                  Request this article
                </button>
              </kb-status>
            } @else if (matches().length === 0) {
              <kb-status
                kind="empty"
                title="No published articles"
                lede="Search looks through the live knowledge base. Nothing has been published yet."
              />
            } @else {
              @for (article of matches(); track article.slug; let i = $index) {
                <button
                  type="button"
                  class="search-option"
                  [class.active]="i === active()"
                  role="option"
                  [id]="'search-opt-' + i"
                  [attr.aria-selected]="i === active()"
                  (click)="openArticle(article.slug)"
                  (mouseenter)="active.set(i)"
                >
                  <span>{{ article.title }}</span>
                  <span class="eyebrow">{{ article.category }}</span>
                </button>
              }
            }
          </div>
          <div class="search-foot">
            <span><kbd kbKey="up down">↑↓</kbd> navigate</span>
            <span><kbd kbKey="enter">↵</kbd> open</span>
            <span><kbd kbKey="esc">esc</kbd> close</span>
          </div>
        </div>
      </div>
    }
  `,
})
export class SearchModalComponent {
  private readonly tenant = inject(TenantStore);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly router = inject(Router);
  private readonly injector = inject(Injector);
  readonly store = inject(ArticlesStore);
  readonly overlay = inject(SearchOverlay);
  readonly term = signal("");
  readonly error = signal<string | null>(null);
  readonly active = signal(0);
  readonly mode = signal<SearchMode>("results");
  readonly confirmDiscard = signal(false);
  readonly requestTopic = signal("");
  readonly requestDetails = signal("");
  readonly busy = signal<string | null>(null);

  private readonly queryInput =
    viewChild<ElementRef<HTMLInputElement>>("query");
  private readonly panel = viewChild<ElementRef<HTMLElement>>("panel");

  readonly matches = computed(() => {
    const term = this.term();
    return this.store
      .articles()
      .filter((article) => matchesQuery(article, term));
  });

  private mirrorTimer: ReturnType<typeof setTimeout> | null = null;

  readonly activeOptionId = computed(() =>
    this.mode() === "results" && this.matches().length
      ? `search-opt-${this.active()}`
      : null,
  );

  readonly emptySearchTitle = computed(
    () => `No articles match "${this.term()}"`,
  );

  constructor() {
    effect(() => {
      if (this.overlay.active()) {
        // Reopening on a filtered knowledge base picks the filter back up.
        this.term.set(this.onKnowledgeBase() ? this.currentQuery() : "");
        this.error.set(null);
        this.active.set(0);
        this.mode.set("results");
        afterNextRender(() => this.queryInput()?.nativeElement.focus(), {
          injector: this.injector,
        });
      }
    });
    effect(() => {
      this.matches();
      this.active.set(0);
    });
  }

  onTerm(event: Event): void {
    this.term.set((event.target as HTMLInputElement).value);
    this.mode.set("results");
    this.mirrorQuery();
  }

  /**
   * On the knowledge base, keep ?q= in step with the typed term so the list
   * behind the modal narrows to the same matches. The URL update skips the
   * view transition so typing stays immediate; the real transition runs when
   * a result is chosen, morphing the (already visible) row into the article.
   */
  private mirrorQuery(): void {
    if (!this.onKnowledgeBase()) {
      return;
    }
    if (this.mirrorTimer !== null) {
      clearTimeout(this.mirrorTimer);
    }
    this.mirrorTimer = setTimeout(() => {
      this.mirrorTimer = null;
      void this.setQuery(this.term().trim() || null, true);
    }, 120);
  }

  private onKnowledgeBase(): boolean {
    return this.router.url.split("?")[0] === "/";
  }

  private currentQuery(): string {
    // The modal is not a routed component, so it reads the live URL.
    const q = this.router.parseUrl(this.router.url).queryParams["q"];
    return typeof q === "string" ? q : "";
  }

  private setQuery(
    q: string | null,
    skipTransition: boolean,
  ): Promise<boolean> {
    return this.router.navigate([], {
      queryParams: { q },
      queryParamsHandling: "merge",
      replaceUrl: true,
      info: skipTransition ? SKIP_VIEW_TRANSITION : undefined,
    });
  }

  /**
   * Close without choosing. The modal fades out first; only then is the
   * background filter cleared with a view transition, so the snapshot never
   * contains the half-faded overlay and the rows float back on a clean page.
   */
  /**
   * Closing while a request is being written asks first: a stray click on
   * the backdrop or an Escape should not throw the text away.
   */
  dismiss(): void {
    if (this.mode() === "request" && this.busy() === null) {
      this.confirmDiscard.set(true);
      return;
    }
    this.forceDismiss();
  }

  keepEditing(): void {
    this.confirmDiscard.set(false);
    this.panel()
      ?.nativeElement.querySelector<HTMLInputElement>(".request-box input")
      ?.focus();
  }

  discardRequest(): void {
    this.confirmDiscard.set(false);
    this.requestTopic.set("");
    this.requestDetails.set("");
    this.mode.set("results");
    this.forceDismiss();
  }

  private forceDismiss(): void {
    if (this.mirrorTimer !== null) {
      clearTimeout(this.mirrorTimer);
      this.mirrorTimer = null;
    }
    this.close();
    if (this.onKnowledgeBase() && this.currentQuery()) {
      setTimeout(() => {
        if (!this.overlay.open() && this.currentQuery()) {
          void this.setQuery(null, false);
        }
      }, SearchOverlay.EXIT_MS + 20);
    }
  }

  onRequestTopic(event: Event): void {
    this.requestTopic.set((event.target as HTMLInputElement).value);
  }

  onRequestDetails(event: Event): void {
    this.requestDetails.set((event.target as HTMLTextAreaElement).value);
  }

  openRequest(): void {
    this.requestTopic.set(this.term().trim());
    this.requestDetails.set("");
    this.confirmDiscard.set(false);
    this.mode.set("request");
  }

  close(): void {
    this.overlay.close();
  }

  @HostListener("document:keydown", ["$event"])
  onKey(event: KeyboardEvent): void {
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === "k") {
      if (!this.tenant.copy().showSearch) {
        return;
      }
      event.preventDefault();
      // Toggle: the same chord that opens the palette closes it again.
      if (this.overlay.active()) {
        this.dismiss();
      } else {
        this.overlay.show();
      }
      return;
    }
    if (!this.overlay.active()) {
      return;
    }
    if (event.key === "Escape") {
      event.preventDefault();
      this.dismiss();
      return;
    }
    if (event.key === "Tab") {
      this.trapFocus(event);
      return;
    }
    if (this.mode() !== "results") {
      return;
    }
    const last = this.matches().length - 1;
    if (event.key === "ArrowDown" && last >= 0) {
      event.preventDefault();
      this.active.set(Math.min(last, this.active() + 1));
    } else if (event.key === "ArrowUp" && last >= 0) {
      event.preventDefault();
      this.active.set(Math.max(0, this.active() - 1));
    } else if (event.key === "Enter") {
      const hit = this.matches()[this.active()];
      if (hit) {
        event.preventDefault();
        this.openArticle(hit.slug);
      }
    }
  }

  openArticle(slug: string): void {
    if (this.mirrorTimer !== null) {
      clearTimeout(this.mirrorTimer);
      this.mirrorTimer = null;
    }
    this.overlay.releaseFocus();
    this.close();
    void this.leaveTo(slug);
  }

  /**
   * Clear ?q= (replacing the history entry) before leaving so Back lands on
   * the unfiltered list, while `pending` keeps the list narrowed for the
   * transition snapshot so the chosen row morphs into the article title.
   */
  private async leaveTo(slug: string): Promise<void> {
    const term = this.term().trim();
    if (this.onKnowledgeBase() && term) {
      this.overlay.pending.set(term);
      await this.setQuery(null, true);
    }
    try {
      await this.router.navigate(["/articles", slug]);
    } finally {
      this.overlay.pending.set(null);
    }
  }

  async submitRequest(event: Event): Promise<void> {
    event.preventDefault();
    const topic = this.requestTopic().trim();
    if (!topic) return;
    await runExclusive(this.busy, "request", async () => {
      try {
        await this.api.post("/api/kb/requests", {
          topic,
          query: this.term() || topic,
          context: this.requestDetails().trim() || null,
        });
      } catch (requestError) {
        toastFailure(this.toasts, requestError);
        return;
      }
      this.error.set(null);
      this.mode.set("sent");
      this.toasts.success("Article request sent.");
    });
  }

  private trapFocus(event: KeyboardEvent): void {
    const root = this.panel()?.nativeElement;
    if (!root) return;
    const focusable = [
      ...root.querySelectorAll<HTMLElement>(
        'button, [href], input, textarea, select, [tabindex]:not([tabindex="-1"])',
      ),
    ].filter((el) => !el.hasAttribute("disabled"));
    if (focusable.length === 0) return;
    const first = focusable[0];
    const last = focusable[focusable.length - 1];
    const current = document.activeElement as HTMLElement | null;
    if (event.shiftKey && current === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && current === last) {
      event.preventDefault();
      first.focus();
    }
  }
}
