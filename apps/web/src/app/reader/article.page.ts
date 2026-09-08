import {
  Component,
  ElementRef,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  signal,
  untracked,
  viewChild,
} from "@angular/core";
import { Router, RouterLink } from "@angular/router";
import { ApiError, describeError } from "../api.service";
import { ArticlesStore } from "../articles.service";
import { DataCache } from "../data-cache.service";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { PublishedArticle, relativeWhen } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { VersionHistoryComponent } from "../shared/version-history.component";
import { SessionStore } from "../session.service";
import { TenantStore } from "../tenant.service";
import { KebabTitleStrategy } from "../shared/title-strategy.service";
import { SideNavComponent } from "./side-nav.component";
import { ReaderStore } from "./reader-store.service";
import { ViewTransitions } from "../shared/view-transitions.service";
import { HeroNameDirective } from "../shared/hero-name.directive";
import { ArticleSkeletonComponent } from "../shared/article-skeleton.component";
import { cachedResource, firstLoad } from "../shared/cached-resource";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import { AutoGrowDirective } from "../shared/auto-grow.directive";
import { IconComponent } from "../shared/icon.component";
import { BusyButtonComponent } from "../shared/busy-button.component";
import { KeyHintDirective } from "../shared/key-hint.directive";
import { AgentAccess } from "../agent/agent-access.service";
import { GuideStep, articleTools, collectSteps } from "../agent/article-tools";

@Component({
  selector: "kb-article",
  imports: [
    AutoGrowDirective,
    RouterLink,
    ArticleBodyComponent,
    AvatarComponent,
    VersionHistoryComponent,
    SideNavComponent,
    StatusBlockComponent,
    HeroNameDirective,
    ArticleSkeletonComponent,
    SlideIndicatorDirective,
    IconComponent,
    BusyButtonComponent,
    KeyHintDirective,
  ],
  template: `
    <div class="kb-layout" [class.solo]="!tenant.copy().showSideNav">
      @if (tenant.copy().showSideNav) {
        <kb-side-nav />
      }
      <main
        id="kb-main"
        [class.is-loading]="loading()"
        [attr.aria-busy]="loading()"
      >
        <!-- Guide mode: an agent (or the reader) steps through the article;
             the pill names the step in focus and moves it. -->
        @if (guide(); as guide) {
          <div
            class="agent-guide glass2"
            role="status"
            aria-live="polite"
            (keydown.escape)="endGuide()"
          >
            <span class="agent-guide-dot" aria-hidden="true"></span>
            <span class="agent-guide-text">
              <strong>Step {{ guide.step }} of {{ guide.total }}</strong>
              <span class="agent-guide-label">{{ guide.label }}</span>
            </span>
            <span class="agent-guide-actions">
              <button
                type="button"
                class="quiet"
                [disabled]="guide.step <= 1"
                (click)="moveGuide(-1)"
                aria-label="Previous step"
              >
                <kb-icon name="chevron" [size]="16" class="flip" />
              </button>
              <button
                type="button"
                class="quiet"
                [disabled]="guide.step >= guide.total"
                (click)="moveGuide(1)"
                aria-label="Next step"
              >
                <kb-icon name="chevron" [size]="16" />
              </button>
              <button type="button" class="quiet" (click)="endGuide()">
                Done <kbd kbKey="esc">esc</kbd>
              </button>
            </span>
          </div>
        }
        @if (error()) {
          <div class="glass status-card">
            <kb-status
              kind="empty"
              [title]="error() ?? 'Unavailable'"
              lede="It may have been unpublished, or the link is out of date."
            >
              <a routerLink="/" class="primary">Back to the knowledge base</a>
            </kb-status>
          </div>
        } @else if (head()) {
          <!-- Each crumb is its own view-transition group, so moving between
               articles only re-draws the crumbs whose text changes. -->
          <nav class="crumb" aria-label="Breadcrumb">
            <span class="crumb-part crumb-root">
              <a routerLink="/">{{ tenant.copy().knowledgeBaseTitle }}</a>
              <span>›</span>
            </span>
            <span class="crumb-part crumb-cat">
              <a
                routerLink="/"
                [queryParams]="{ category: head()!.category }"
                >{{ head()!.category }}</a
              >
              <span>›</span>
            </span>
            <span class="crumb-part crumb-page" aria-current="page">{{
              head()!.title
            }}</span>
          </nav>
          <div class="article-head">
            <a routerLink="/" class="back-link">← All articles</a>
            <div class="quiet-actions pill-group glass2 flat">
              <button
                type="button"
                class="quiet act-follow"
                [disabled]="!detail()"
                [attr.aria-pressed]="subscribed()"
                [class.on]="subscribed()"
                [class.animate]="pulse() === 'subscribe'"
                (click)="toggleSubscription()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <g class="fbell-body">
                    <path
                      d="M6.5 9a5.5 5.5 0 0 1 11 0c0 6 2.5 7.5 2.5 7.5H4S6.5 15 6.5 9"
                    />
                  </g>
                  <path
                    class="fbell-clapper"
                    d="M10.4 20.5a1.7 1.7 0 0 0 3.2 0"
                  />
                  <g class="fbell-badge">
                    <circle
                      class="badge-dot"
                      cx="18"
                      cy="6"
                      r="4.6"
                      stroke="none"
                    />
                    <path class="badge-plus" d="M18 3.9v4.2M15.9 6h4.2" />
                    <path class="badge-check" d="M15.9 6.2l1.4 1.4 2.6-2.8" />
                  </g>
                </svg>
                <span class="act-label">{{
                  subscribed() ? "Following" : "Follow"
                }}</span>
              </button>
              <button
                type="button"
                class="quiet act-save"
                [disabled]="!detail()"
                [attr.aria-pressed]="bookmarked()"
                [class.on]="bookmarked()"
                [class.animate]="pulse() === 'bookmark'"
                (click)="toggleBookmark()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linejoin="round"
                >
                  <path
                    class="star"
                    d="M12 3.4l2.6 5.4 5.9.9-4.3 4.1 1 5.9L12 16.9l-5.2 2.8 1-5.9-4.3-4.1 5.9-.9z"
                  />
                  <g class="star-sparkles" fill="currentColor" stroke="none">
                    <path
                      class="sparkle"
                      d="M20.2 1.6Q20.2 3.4 22 3.4Q20.2 3.4 20.2 5.2Q20.2 3.4 18.4 3.4Q20.2 3.4 20.2 1.6z"
                    />
                    <path
                      class="sparkle"
                      d="M3.4 2.4Q3.4 3.7 4.7 3.7Q3.4 3.7 3.4 5Q3.4 3.7 2.1 3.7Q3.4 3.7 3.4 2.4z"
                    />
                    <path
                      class="sparkle"
                      d="M22 11.6Q22 12.7 23.1 12.7Q22 12.7 22 13.8Q22 12.7 20.9 12.7Q22 12.7 22 11.6z"
                    />
                  </g>
                </svg>
                <span class="act-label">{{
                  bookmarked() ? "Saved" : "Save"
                }}</span>
              </button>
              <button
                type="button"
                class="quiet act-print"
                [disabled]="!detail()"
                [class.animate]="pulse() === 'print'"
                (click)="recordPrint()"
              >
                <svg
                  class="act-icon"
                  aria-hidden="true"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <g class="print-sheet">
                    <path class="sheet-paper" d="M7.5 2.5h9v7h-9z" />
                    <path d="M10 5.2h4M10 7.4h2.5" />
                  </g>
                  <path
                    class="print-body"
                    d="M6.5 9.5h11a3 3 0 0 1 3 3v4H3.5v-4a3 3 0 0 1 3-3z"
                  />
                  <g class="print-out">
                    <path class="sheet-paper" d="M7.5 14.5h9v6h-9z" />
                    <path d="M10 17.5h4" />
                  </g>
                </svg>
                <span class="act-label">Print</span>
              </button>
            </div>
          </div>
          <header class="article-top">
            <h1 class="article-title" kbHeroName="article-title">
              {{ head()!.title }}
            </h1>
            <div class="meta-row">
              <span class="eyebrow">{{ head()!.category }}</span>
              @if (detail()) {
                @if (detail()!.version) {
                  <span class="chip plain"
                    >Version {{ detail()!.version }}</span
                  >
                }
                @if (detail()!.publishedAt) {
                  <span class="chip ok">
                    Reviewed {{ relativeWhen(detail()!.publishedAt) }}
                  </span>
                }
                @if (tenant.copy().showStale || !detail()!.stale) {
                  <span class="chip" [class.stale]="detail()!.stale">
                    {{ freshness() }}
                  </span>
                }
              }
            </div>
          </header>
          <!-- Everything below the header slides in on an article swap. The
               header itself is animated by the view transition, so it must
               not sit inside this moving box (its group follows the live
               element and would move twice). -->
          <div
            class="article-flow"
            [class.swap-a]="vt.swap() > 0 && vt.swap() % 2 === 0"
            [class.swap-b]="vt.swap() % 2 === 1"
            [style.--swap-from]="vt.swapDir() === 'prev' ? '-56px' : '56px'"
          >
            @if (detail()) {
              <div class="fold-stack">
                @if (detail()!.byline; as byline) {
                  <div class="byline-card glass flat">
                    <kb-avatar
                      [photoUrl]="byline.photoUrl"
                      [initials]="byline.initials"
                      [name]="byline.name"
                    />
                    <div>
                      <p>
                        <strong
                          >Reviewed &amp; approved by {{ byline.name }}</strong
                        >
                        @if (byline.title) {
                          <span class="page-lede"> · {{ byline.title }}</span>
                        }
                      </p>
                      @if (detail()!.publishedAt) {
                        <p class="page-lede">
                          Approved {{ relativeWhen(detail()!.publishedAt) }}
                        </p>
                      }
                    </div>
                  </div>
                }
                @if (detail()!.releaseChanges; as changes) {
                  <div class="fold-card glass flat">
                    <button
                      type="button"
                      class="fold-btn"
                      [attr.aria-expanded]="changedOpen()"
                      (click)="changedOpen.set(!changedOpen())"
                    >
                      <kb-icon name="chevron" [size]="13" [stroke]="1.8" />
                      <span>What changed in this release</span>
                      <small>
                        {{ changes.previousVersion || "unversioned" }} →
                        {{ changes.currentVersion || "unversioned" }}
                      </small>
                    </button>
                    @if (changedOpen()) {
                      <div class="fold-body">
                        @if (changes.changedSections.length) {
                          <ul>
                            @for (
                              section of changes.changedSections;
                              track section
                            ) {
                              <li>{{ section }}</li>
                            }
                          </ul>
                        } @else {
                          <p>
                            Changes are detected automatically by comparing this
                            article to its previous published version.
                          </p>
                        }
                      </div>
                    }
                  </div>
                }
                <kb-version-history [versions]="detail()!.versionHistory" />
              </div>
              <kb-article-body
                [markdown]="detail()!.body"
                [images]="detail()!.images"
                [view]="view()"
              />
              <section class="helpful">
                <span>Was this article helpful?</span>
                <div class="pill-group segmented" kbSlideIndicator=".quiet.on">
                  <button
                    type="button"
                    class="quiet"
                    [attr.aria-pressed]="voted() === 'yes'"
                    [class.on]="voted() === 'yes'"
                    (click)="vote(true)"
                  >
                    Yes
                  </button>
                  <button
                    type="button"
                    class="quiet"
                    [attr.aria-pressed]="voted() === 'no'"
                    [class.on]="voted() === 'no'"
                    (click)="vote(false)"
                  >
                    No
                  </button>
                </div>
                @if (voteMessage()) {
                  <span class="page-lede">{{ voteMessage() }}</span>
                }
              </section>
              <section class="surface-card pad glass feedback-card">
                <h2>Send feedback</h2>
                <p class="page-lede">
                  Private note to the documentation team.
                  <strong>Do not include patient information.</strong>
                </p>
                <form
                  (submit)="sendFeedback($event)"
                  [attr.aria-busy]="busy() === 'feedback'"
                  style="margin-top: 14px"
                >
                  <label class="field">
                    <span>What should change?</span>
                    <textarea
                      kbAutoGrow
                      name="message"
                      rows="3"
                      required
                      [disabled]="busy() === 'feedback'"
                    ></textarea>
                  </label>
                  <button
                    kbBusyButton
                    type="submit"
                    class="primary"
                    key="feedback"
                    [busy]="busy()"
                    idle="Send"
                    active="Sending…"
                  ></button>
                </form>
              </section>
            } @else {
              <kb-article-skeleton bodyOnly />
            }
          </div>
        } @else if (loading()) {
          <kb-article-skeleton />
        }
      </main>
    </div>
  `,
})
export class ArticlePage {
  readonly slug = input.required<string>();
  /** Screenshot open at full size (`?view=`), handed to the body. */
  readonly view = input<string>();

  private readonly router = inject(Router);
  readonly session = inject(SessionStore);
  private readonly reader = inject(ReaderStore);
  readonly tenant = inject(TenantStore);
  readonly vt = inject(ViewTransitions);
  private readonly store = inject(ArticlesStore);
  private readonly cache = inject(DataCache).scope("kb");
  private readonly article = cachedResource<PublishedArticle | null>(
    this.cache,
    () => `/api/kb/articles/${encodeURIComponent(this.slug())}`,
    null,
  );
  /**
   * The article on screen. While the next slug loads, the previous one stays
   * visible so the layout does not collapse to a skeleton and jump back; a
   * failed read clears it so the message stands on its own.
   */
  readonly detail = linkedSignal<
    { failed: boolean; loaded: PublishedArticle | null },
    PublishedArticle | null
  >({
    source: () => ({
      failed: !!this.article.error(),
      loaded: this.article.hasValue() ? this.article.value() : null,
    }),
    computation: (read, previous) =>
      read.failed ? null : (read.loaded ?? previous?.value ?? null),
  });
  /** A missing article is a full-page 404, not a message on this one. */
  readonly error = computed(() => {
    const failed = this.article.error();
    return !failed || missing(failed) ? null : describeError(failed);
  });
  readonly loading = firstLoad(this.article);
  readonly voteMessage = signal<string | null>(null);
  readonly voted = signal<"yes" | "no" | null>(null);
  readonly bookmarked = computed(() =>
    this.reader.isBookmarked(this.detail()?.slug),
  );
  readonly subscribed = computed(() =>
    this.reader.isSubscribed(this.detail()?.category),
  );
  readonly changedOpen = signal(false);
  readonly busy = signal<string | null>(null);

  // ---- Guide mode (WebMCP): see ../agent/article-tools.ts ----
  private readonly access = inject(AgentAccess);
  private readonly hostElement =
    inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly body = viewChild(ArticleBodyComponent);
  /** The step an agent has put in focus, with the total for the pill. */
  readonly guide = signal<{
    step: number;
    total: number;
    label: string;
  } | null>(null);
  readonly guideStep = computed(() => this.guide()?.step ?? null);

  bodyRoot(): HTMLElement | null {
    return this.hostElement.querySelector<HTMLElement>("article.markdown");
  }

  /** Scroll a step into view, mark it, and update the pill. */
  focusStep(step: GuideStep, total: number): void {
    this.clearStepMarks();
    step.heading.classList.add("agent-step");
    for (const el of step.body) {
      el.classList.add("agent-step-body");
    }
    step.heading.scrollIntoView({ behavior: "smooth", block: "center" });
    this.guide.set({ step: step.number, total, label: step.label });
  }

  moveGuide(delta: number): void {
    const steps = collectSteps(this.bodyRoot());
    const current = this.guideStep() ?? 0;
    const next = steps.find((s) => s.number === current + delta);
    if (next) {
      this.focusStep(next, steps.length);
    }
  }

  endGuide(): void {
    this.clearStepMarks();
    this.guide.set(null);
  }

  closeImage(): void {
    this.body()?.closePreview();
  }

  private clearStepMarks(): void {
    for (const el of this.hostElement.querySelectorAll(
      ".agent-step, .agent-step-body",
    )) {
      el.classList.remove("agent-step", "agent-step-body");
    }
  }
  readonly relativeWhen = relativeWhen;

  /**
   * Title and category are known from the listing before the body arrives,
   * so the header (and the view-transition hero) renders immediately.
   */
  readonly head = computed<{ title: string; category: string } | null>(() => {
    const detail = this.detail();
    if (detail) return detail;
    const slug = this.slug();
    return this.store.articles().find((a) => a.slug === slug) ?? null;
  });

  readonly freshness = computed(() => {
    const article = this.detail();
    if (!article) return "";
    if (article.stale) return "Stale";
    if (article.verification?.outcome === "passed") return "Verified";
    return "Current";
  });

  private readonly titles = inject(KebabTitleStrategy);

  constructor() {
    this.access.expose(articleTools(this));
    this.access.describePage(() => {
      const article = this.detail();
      const steps = collectSteps(this.bodyRoot());
      return {
        kind: "article",
        slug: this.slug(),
        title: this.head()?.title ?? null,
        category: this.head()?.category ?? null,
        version: article?.version ?? null,
        publishedAt: article?.publishedAt ?? null,
        freshness: this.freshness() || null,
        stale: article?.stale ?? null,
        stepCount: steps.length,
        stepInFocus: this.guideStep(),
        saved: this.bookmarked(),
        followingCategory: this.subscribed(),
        screenshotOpen: !!this.view(),
      };
    });
    // The route title is a placeholder until the record names itself.
    effect(() => {
      const head = this.head();
      if (head) {
        this.titles.setPageTitle(head.title);
      }
    });
    // The generated body always opens with an Overview section, which is the
    // one paragraph written to summarise the article.
    effect(() => {
      const body = this.detail()?.body;
      if (body) {
        this.titles.setPageDescription(overviewOf(body));
      }
    });
    effect(() => {
      const slug = this.slug();
      untracked(() => {
        this.vt.hero.set(slug);
        // Keep the current article visible while the next one loads so the
        // layout does not collapse to a skeleton and jump back.
        this.voteMessage.set(null);
        this.voted.set(null);
        this.voteSent = null;
        if (this.voteTimer !== null) {
          clearTimeout(this.voteTimer);
          this.voteTimer = null;
        }
        this.changedOpen.set(false);
        this.guide.set(null);
      });
    });
    effect(() => {
      const failed = this.article.error();
      if (failed && missing(failed)) {
        // Full-page 404; the address stays in the bar so it can be shown.
        void this.router.navigate(["/not-found"], { skipLocationChange: true });
      }
    });
  }

  /**
   * Which action just changed state, so its icon runs its one-shot flourish
   * (bell ring, sparkles, printed page). Dropped for a frame first so the
   * same flourish can replay on the next toggle.
   */
  readonly pulse = signal<"subscribe" | "bookmark" | "print" | null>(null);

  private celebrate(kind: "subscribe" | "bookmark" | "print"): void {
    this.pulse.set(null);
    requestAnimationFrame(() => this.pulse.set(kind));
  }

  /**
   * Follow, save and print are optimistic: the button changes the moment it
   * is pressed and the store settles with the server behind it (and puts the
   * state back if that fails). A second press while one is in flight is
   * ignored rather than shown as loading.
   */
  private readonly inFlight = new Set<string>();

  private async once(key: string, work: () => Promise<void>): Promise<void> {
    if (this.inFlight.has(key)) {
      return;
    }
    this.inFlight.add(key);
    try {
      await work();
    } finally {
      this.inFlight.delete(key);
    }
  }

  async toggleBookmark(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await this.once("bookmark", async () => {
      this.celebrate("bookmark");
      await this.reader.toggleBookmark(slug);
    });
  }

  async toggleSubscription(): Promise<void> {
    const category = this.detail()?.category;
    if (!category) return;
    await this.once("subscribe", async () => {
      this.celebrate("subscribe");
      await this.reader.toggleSubscription(category);
    });
  }

  async recordPrint(): Promise<void> {
    const slug = this.detail()?.slug;
    if (!slug) return;
    await this.once("print", async () => {
      this.celebrate("print");
      // The print dialog is what the reader asked for; the count is ours.
      window.print();
      await this.reader.recordPrint(slug);
    });
  }

  async sendFeedback(event: Event): Promise<void> {
    event.preventDefault();
    const slug = this.detail()?.slug;
    if (!slug) return;
    const form = event.target as HTMLFormElement;
    const message = String(new FormData(form).get("message") ?? "");
    await runExclusive(this.busy, "feedback", async () => {
      if (await this.reader.sendFeedback(slug, message)) {
        form.reset();
      }
    });
  }

  /**
   * The vote shows at once and is sent a moment later, so flipping between
   * Yes and No costs one request for the final answer rather than one per
   * press. Only a change from what the server last heard is sent, and a
   * failure puts the earlier answer back.
   */
  vote(helpful: boolean): void {
    const slug = this.detail()?.slug;
    const choice = helpful ? "yes" : "no";
    if (!slug || this.voted() === choice) {
      return;
    }
    this.voted.set(choice);
    this.voteMessage.set("Thanks for the feedback.");
    if (this.voteTimer !== null) {
      clearTimeout(this.voteTimer);
    }
    this.voteTimer = setTimeout(() => {
      this.voteTimer = null;
      void this.flushVote(slug);
    }, VOTE_SETTLE_MS);
  }

  private voteTimer: ReturnType<typeof setTimeout> | null = null;
  /** What the server last acknowledged for this article. */
  private voteSent: "yes" | "no" | null = null;
  private voteSending = false;

  private async flushVote(slug: string): Promise<void> {
    if (this.voteSending) {
      return;
    }
    const choice = this.voted();
    if (!choice || choice === this.voteSent || this.detail()?.slug !== slug) {
      return;
    }
    this.voteSending = true;
    try {
      if (await this.reader.vote(slug, choice === "yes")) {
        this.voteSent = choice;
      } else {
        this.voted.set(this.voteSent);
        this.voteMessage.set("Could not record that vote.");
      }
    } finally {
      this.voteSending = false;
    }
    // The answer may have changed again while the request was out.
    if (this.voted() !== this.voteSent && this.voted()) {
      void this.flushVote(slug);
    }
  }
}

/** How long a helpfulness answer may still change before it is sent. */
const VOTE_SETTLE_MS = 600;

/** The read failed because the article is not published, or not there at all. */
function missing(failed: Error): boolean {
  return failed instanceof ApiError && failed.status === 404;
}

/**
 * Pull the Overview paragraph out of a generated article body. Anything else
 * (a body that lost its Overview, or one that leads with a fenced descriptor)
 * falls back to the route's own description.
 */
function overviewOf(markdown: string): string | null {
  const match = /^##\s+Overview\s*\n+([^\n]+)/m.exec(markdown);
  return match?.[1]?.trim() || null;
}
