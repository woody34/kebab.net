import { Component, effect, inject, signal, untracked } from "@angular/core";
import {
  NavigationCancel,
  NavigationEnd,
  NavigationError,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from "@angular/router";
import { takeUntilDestroyed, toSignal } from "@angular/core/rxjs-interop";
import { filter, map, startWith } from "rxjs";
import { AssistantWidgetComponent } from "./assistant/assistant-widget.component";
import { SearchModalComponent } from "./search/search-modal.component";
import { SearchOverlay } from "./search/search-overlay.service";
import { SessionStore } from "./session.service";
import { TenantStore } from "./tenant.service";
import { InboxStore } from "./inbox.service";
import { relativeWhen } from "./models";
import { ProfileStore } from "./profile.service";
import { Presence } from "./shared/presence";
import { SignOutFlow } from "./auth/sign-out.service";
import { AvatarComponent } from "./shared/avatar.component";
import { SlideIndicatorDirective } from "./shared/slide-indicator.directive";
import { StatusBlockComponent } from "./shared/status-block.component";
import { ToastsComponent } from "./shared/toasts.component";
import { KeyHintDirective } from "./shared/key-hint.directive";
import { IconComponent } from "./shared/icon.component";
import { DismissableDirective } from "./shared/dismissable.directive";
import { AgentAccess } from "./agent/agent-access.service";
import { ShellAgentTools } from "./agent/shell-tools.service";

/**
 * App shell: the orb field, one floating glass toolbar (brand, role-aware
 * nav, search, inbox, theme, account menu), and the routed page. Sign out
 * lives in the account menu so the toolbar has fewer top-level choices.
 */
@Component({
  selector: "kb-root",
  imports: [
    KeyHintDirective,
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    SearchModalComponent,
    AssistantWidgetComponent,
    AvatarComponent,
    SlideIndicatorDirective,
    StatusBlockComponent,
    ToastsComponent,
    IconComponent,
    DismissableDirective,
  ],
  template: `
    <a class="skip-link" href="#kb-main" (click)="skipToContent($event)">
      Skip to main content
    </a>
    <p class="sr-only" role="status" aria-live="polite">{{ announced() }}</p>
    <div class="orbs" aria-hidden="true">
      <span class="o1"></span>
      <span class="o2"></span>
      <span class="o3"></span>
      <span class="o4"></span>
      <span class="o5"></span>
    </div>
    @if (!session.checked()) {
      <div class="session-check" role="status" aria-live="polite">
        <div class="glass status-card">
          <kb-status kind="loading" title="Checking your session" />
        </div>
      </div>
    } @else {
      @if (session.signingIn()) {
        <div class="login-wait glass2" role="status" aria-live="polite">
          <span class="login-wait-mark" aria-hidden="true">
            <kb-avatar [name]="session.signInName()" />
          </span>
          <p class="login-wait-title">Signing you in</p>
          <p class="login-wait-step">{{ session.signInStage() }}</p>
          <span class="login-wait-bar" aria-hidden="true"><i></i></span>
        </div>
      }
      @if (session.identity(); as identity) {
        <div class="toolbar-wrap" [class.leaving]="session.signingOut()">
          <header class="toolbar glass2">
            <a routerLink="/" class="brand" title="Knowledge Base home">
              @if (copy().logoUrl) {
                <img [src]="copy().logoUrl!" [alt]="copy().companyName" />
              } @else {
                <span class="brand-mark" aria-hidden="true"></span>
              }
              <span class="brand-text">
                <span>{{ copy().logoText }}</span>
                @if (copy().companyName !== copy().logoText) {
                  <small>{{ copy().companyName }}</small>
                }
              </span>
            </a>
            <nav
              class="tb-nav"
              kbSlideIndicator="a.active"
              aria-label="Primary"
            >
              @if (copy().showKnowledgeBaseNav) {
                <a
                  routerLink="/"
                  routerLinkActive="active"
                  [routerLinkActiveOptions]="{ exact: true }"
                  >{{ copy().knowledgeBaseNavTitle }}</a
                >
              }
              @if (session.mayReview()) {
                <a routerLink="/reviews" routerLinkActive="active">{{
                  copy().reviewNavTitle
                }}</a>
              }
              @if (session.mayAdmin()) {
                <a routerLink="/feedback" routerLinkActive="active">{{
                  copy().feedbackNavTitle
                }}</a>
              }
              <a routerLink="/settings" routerLinkActive="active">{{
                copy().settingsNavTitle
              }}</a>
              @if (session.mayControl()) {
                <a routerLink="/control" routerLinkActive="active">{{
                  copy().controlNavTitle
                }}</a>
              }
            </nav>
            <span class="tb-spacer"></span>
            @if (copy().showSearch && !search.inlineHost()) {
              <button
                type="button"
                class="tb-search"
                title="Search (⌘K)"
                (click)="search.show()"
              >
                <kb-icon name="search" />
                <span>Search</span>
                <kbd kbKey="k">⌘K</kbd>
              </button>
            }
            @if (agent.running() > 0) {
              <span class="agent-chip glass2" role="status" aria-live="polite">
                <span class="agent-chip-dot" aria-hidden="true"></span>
                Agent working
              </span>
            }
            <button
              #bell
              type="button"
              class="icon-btn"
              [class.ringing]="bellRinging()"
              [attr.aria-label]="copy().notificationsTitle"
              [attr.aria-expanded]="inboxOpen()"
              (click)="toggleInbox()"
              (animationend)="bellRinging.set(false)"
            >
              <svg
                class="bell"
                aria-hidden="true"
                width="18"
                height="18"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linejoin="round"
                stroke-linecap="round"
              >
                <path
                  class="bell-body"
                  d="M6 16V11a6 6 0 0 1 12 0v5l1.5 2h-15z"
                />
                <path class="bell-clapper" d="M10 21a2 2 0 0 0 4 0" />
              </svg>
              @if (inbox.unread()) {
                <span class="unread-dot"></span>
              }
            </button>
            <button
              type="button"
              class="icon-btn theme-toggle"
              [class.is-dark]="dark()"
              [class.animate]="themeToggled()"
              [attr.aria-label]="
                dark() ? 'Switch to light theme' : 'Switch to dark theme'
              "
              (click)="toggleTheme()"
            >
              <svg
                class="theme-icon"
                aria-hidden="true"
                width="18"
                height="18"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                stroke-width="2"
                stroke-linecap="round"
                stroke-linejoin="round"
              >
                <g class="sun">
                  <circle class="sun-core" cx="12" cy="12" r="4.2" />
                  <g transform="rotate(0 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(45 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(90 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(135 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(180 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(225 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(270 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                  <g transform="rotate(315 12 12)">
                    <line class="ray" x1="12" y1="2.5" x2="12" y2="5" />
                  </g>
                </g>
                <path
                  class="moon"
                  d="M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z"
                />
                <g class="sparkles" fill="currentColor" stroke="none">
                  <!-- Four-point stars in the clear space the crescent
                       leaves at the top right, so they read against the
                       button rather than over the moon. -->
                  <path
                    class="sparkle"
                    d="M18 3Q18 6 21 6Q18 6 18 9Q18 6 15 6Q18 6 18 3z"
                  />
                  <path
                    class="sparkle"
                    d="M21.5 9.7Q21.5 11.5 23.3 11.5Q21.5 11.5 21.5 13.3Q21.5 11.5 19.7 11.5Q21.5 11.5 21.5 9.7z"
                  />
                  <path
                    class="sparkle"
                    d="M14 1.6Q14 3 15.4 3Q14 3 14 4.4Q14 3 12.6 3Q14 3 14 1.6z"
                  />
                </g>
              </svg>
            </button>
            <button
              #account
              type="button"
              class="tb-avatar"
              aria-label="Account"
              [attr.aria-expanded]="acctOpen()"
              (click)="toggleAccount()"
            >
              <kb-avatar
                [photoUrl]="profiles.photoUrl()"
                [name]="profiles.displayName()"
              />
            </button>

            @if (inboxOpen()) {
              <div
                class="pop notif-panel"
                [class.closing]="inboxClosing()"
                tabindex="-1"
                role="group"
                [attr.aria-label]="copy().notificationsTitle"
                [kbDismissable]="inboxPop"
                [dismissIgnore]="bell"
              >
                <div class="notif-head">
                  <span>{{ copy().notificationsTitle }}</span>
                  <button
                    type="button"
                    class="linkish"
                    [disabled]="inbox.unread() === 0 || inbox.loading()"
                    (click)="inbox.markAllRead()"
                  >
                    {{ copy().notificationsMarkAll }}
                  </button>
                </div>
                <div class="notif-list">
                  @if (inbox.loading()) {
                    <kb-status kind="loading" title="Loading notifications" />
                  } @else if (inbox.items().length === 0) {
                    <kb-status
                      kind="empty"
                      layout="list"
                      [title]="copy().notificationsEmpty"
                      lede="Publish events and article-request updates appear here."
                    />
                  } @else {
                    @for (item of inbox.items(); track item.id) {
                      @if (inboxRoute(item.href); as link) {
                        <a
                          class="notif-row"
                          [class.unread]="!item.readAt"
                          [routerLink]="link"
                          (click)="openInboxItem(item.id)"
                        >
                          <span class="dot"></span>
                          <span>
                            <strong>{{ item.title }}</strong>
                            <small>{{ relativeWhen(item.createdAt) }}</small>
                          </span>
                        </a>
                      } @else {
                        <button
                          type="button"
                          class="notif-row"
                          [class.unread]="!item.readAt"
                          (click)="openInboxItem(item.id)"
                        >
                          <span class="dot"></span>
                          <span>
                            <strong>{{ item.title }}</strong>
                            <small>{{ relativeWhen(item.createdAt) }}</small>
                          </span>
                        </button>
                      }
                    }
                  }
                </div>
                <a
                  class="notif-foot"
                  routerLink="/settings"
                  [queryParams]="{ focus: 'inbox' }"
                  (click)="closeMenus()"
                >
                  {{ copy().notificationsViewAll }}
                </a>
              </div>
            }

            @if (acctOpen()) {
              <div
                class="pop acct-menu"
                [class.closing]="acctClosing()"
                tabindex="-1"
                role="group"
                aria-label="Account"
                [kbDismissable]="acctPop"
                [dismissIgnore]="account"
              >
                <div class="acct-head">
                  <kb-avatar
                    [photoUrl]="profiles.photoUrl()"
                    [name]="profiles.displayName()"
                  />
                  <span class="acct-id">
                    <strong>{{ profiles.displayName() }}</strong>
                    @if (identity.email) {
                      <span>{{ identity.email }}</span>
                    }
                  </span>
                  <span class="chip role plain acct-role">{{
                    session.role()
                  }}</span>
                </div>
                <div class="menu-sep"></div>
                <a
                  class="menu-item"
                  routerLink="/settings"
                  (click)="closeMenus()"
                >
                  {{ copy().settingsNavTitle }}
                </a>
                <button
                  type="button"
                  class="menu-item danger"
                  (click)="signOut()"
                >
                  {{ copy().signOutTitle }}
                </button>
              </div>
            }
          </header>
        </div>
      }
      <!-- One outlet for both signed-in and signed-out routes: swapping
           outlets recreates the page (and replays its entrance) whenever
           the identity changes. -->
      <div class="page-wrap" [class.bare]="!session.identity()">
        <router-outlet />
      </div>
      @if (session.identity()) {
        <div [class.leaving]="session.signingOut()">
          <kb-search-modal />
          @defer (on idle) {
            <kb-assistant />
          } @error {
            <p class="assistant-unavailable" role="status">
              The assistant could not be loaded.
            </p>
          }
        </div>
      }
    }
    @if (agent.confirmation(); as ask) {
      <div class="agent-confirm-backdrop" data-dismiss-keep>
        <div
          class="agent-confirm glass2"
          role="alertdialog"
          aria-modal="true"
          aria-labelledby="agent-confirm-title"
          (keydown.escape)="ask.resolve(false)"
        >
          <p class="agent-confirm-eyebrow">
            <span class="agent-chip-dot" aria-hidden="true"></span>
            An assistant wants to
          </p>
          <h2 id="agent-confirm-title">{{ ask.title }}</h2>
          @if (ask.detail) {
            <p class="agent-confirm-detail">{{ ask.detail }}</p>
          }
          <div class="agent-confirm-actions">
            <button type="button" class="quiet" (click)="ask.resolve(false)">
              Not now <kbd kbKey="esc">esc</kbd>
            </button>
            <button
              type="button"
              class="primary agent-allow"
              (click)="ask.resolve(true)"
            >
              Allow
            </button>
          </div>
        </div>
      </div>
    }
    <kb-toasts />
  `,
})
export class AppComponent {
  readonly tenant = inject(TenantStore);
  readonly agent = inject(AgentAccess);
  /** Registers the app-wide WebMCP tools for the life of the shell. */
  private readonly shellTools = inject(ShellAgentTools);
  /** The allow button takes focus so Enter or Escape answers at once. */
  private readonly focusConfirm = effect(() => {
    if (this.agent.confirmation()) {
      untracked(() =>
        queueMicrotask(() =>
          document.querySelector<HTMLElement>(".agent-allow")?.focus(),
        ),
      );
    }
  });
  readonly session = inject(SessionStore);
  private readonly signOutFlow = inject(SignOutFlow);
  readonly inbox = inject(InboxStore);
  readonly profiles = inject(ProfileStore);
  readonly search = inject(SearchOverlay);
  private readonly router = inject(Router);
  readonly inboxPop = new Presence(140);
  readonly acctPop = new Presence(140);
  readonly inboxOpen = this.inboxPop.mounted;
  readonly inboxClosing = this.inboxPop.closing;
  readonly acctOpen = this.acctPop.mounted;
  readonly acctClosing = this.acctPop.closing;
  readonly relativeWhen = relativeWhen;
  readonly copy = this.tenant.copy;
  readonly dark = this.tenant.dark;

  /** Current URL after redirects; drives the route announcement below. */
  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
      startWith(this.router.url),
    ),
    { initialValue: this.router.url },
  );

  /**
   * A router navigation swaps the page without a document load, so nothing
   * reaches a screen reader on its own. Mirroring the new document title into
   * a polite live region is what tells the reader where they landed.
   */
  readonly announced = signal("");

  constructor() {
    void this.session.ensure();
    let first = true;
    effect(() => {
      this.url();
      if (first) {
        // The initial load announces itself; only route changes need this.
        first = false;
        return;
      }
      // The title strategy runs after NavigationEnd, so read it next tick.
      setTimeout(() => this.announced.set(document.title), 80);
    });
  }

  /**
   * Move both focus and the viewport to the routed page. Pages render their
   * own <main id="kb-main">, and a plain fragment href would be handled by the
   * router, so do it here and keep the href as the no-JS fallback.
   */
  skipToContent(event: Event): void {
    const main = document.querySelector<HTMLElement>("main");
    if (!main) {
      return;
    }
    event.preventDefault();
    if (!main.hasAttribute("tabindex")) {
      main.setAttribute("tabindex", "-1");
    }
    main.focus();
    main.scrollIntoView({ block: "start" });
  }

  /** Set on the first toggle so the icon morph does not play on page load. */
  readonly themeToggled = signal(false);

  /**
   * The sign-in overlay comes down once the router has landed somewhere
   * other than the login page, after that page has had a frame to paint;
   * or when sign-in failed and the router is idle back on login.
   */
  private readonly signInRelease = this.router.events
    .pipe(
      filter(
        (event) =>
          event instanceof NavigationEnd ||
          event instanceof NavigationCancel ||
          event instanceof NavigationError,
      ),
      takeUntilDestroyed(),
    )
    .subscribe(() => {
      if (!this.session.signingIn()) {
        return;
      }
      setTimeout(() => {
        const onLogin = this.router.url.startsWith("/login");
        const idle = !this.router.getCurrentNavigation();
        if (!onLogin || (idle && !this.session.identity())) {
          this.session.signingIn.set(false);
        }
      }, 150);
    });

  toggleTheme(): void {
    this.themeToggled.set(true);
    this.tenant.choose(this.dark() ? "light" : "dark");
  }

  /** True while the bell's one-shot ring plays after a click. */
  readonly bellRinging = signal(false);

  /** The popovers take focus on open and hand it back on close (kbDismissable). */
  toggleInbox(): void {
    if (!this.inboxOpen()) {
      this.bellRinging.set(true);
    }
    this.acctPop.hide();
    this.inboxPop.toggle();
  }

  toggleAccount(): void {
    this.inboxPop.hide();
    this.acctPop.toggle();
  }

  inboxRoute(href: string | null | undefined): string | null {
    return href?.startsWith("/") && !href.startsWith("//") ? href : null;
  }

  openInboxItem(id: string): void {
    void this.inbox.markRead(id);
    this.closeMenus();
  }

  async signOut(): Promise<void> {
    this.closeMenus();
    await this.signOutFlow.run();
  }

  closeMenus(): void {
    this.inboxPop.hide();
    this.acctPop.hide();
  }
}
