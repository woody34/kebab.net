import {
  Component,
  HostListener,
  computed,
  inject,
  signal,
} from "@angular/core";
import {
  NavigationEnd,
  Router,
  RouterLink,
  RouterLinkActive,
  RouterOutlet,
} from "@angular/router";
import { toSignal } from "@angular/core/rxjs-interop";
import { filter, map, startWith } from "rxjs";
import { SearchModalComponent } from "./search/search-modal.component";
import { SearchOverlay } from "./search/search-overlay";
import { SessionStore } from "./session";
import { TenantStore } from "./tenant";
import { InboxStore } from "./inbox";
import { relativeWhen } from "./models";
import { StatusBlockComponent } from "./shared/status-block.component";
import { ToastsComponent } from "./shared/toasts.component";

@Component({
  selector: "kb-root",
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    SearchModalComponent,
    StatusBlockComponent,
    ToastsComponent,
  ],
  template: `
    @if (!session.checked()) {
      <div class="login-shell" role="status" aria-live="polite">
        <div class="login-hero">
          <div class="banner-dots" aria-hidden="true"></div>
          <div class="banner-inner">
            <p class="wordmark">{{ copy().logoText }}</p>
            <h1>{{ copy().appTitle }}</h1>
          </div>
        </div>
        <div class="login-card">
          <kb-status kind="loading" title="Checking your session" />
        </div>
      </div>
    } @else {
      @if (session.identity(); as identity) {
        <header class="top-nav">
          <nav aria-label="Primary">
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
          <div class="nav-end">
            <span class="nav-email">{{
              identity.email ?? session.displayName()
            }}</span>
            <button
              type="button"
              class="icon-btn"
              [attr.aria-label]="copy().notificationsTitle"
              (click)="toggleInbox($event)"
            >
              <svg
                aria-hidden="true"
                viewBox="0 0 20 20"
                fill="none"
                width="14"
                height="14"
              >
                <path
                  d="M10 2.5a5 5 0 0 0-5 5v3l-1.5 3h13L15 10.5v-3a5 5 0 0 0-5-5Zm-1.8 12.5a1.9 1.9 0 0 0 3.6 0"
                  stroke="currentColor"
                  stroke-width="1.4"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                />
              </svg>
              @if (inbox.unread()) {
                <span class="unread-dot"></span>
              }
            </button>
            <button
              type="button"
              class="icon-btn"
              [attr.aria-label]="
                dark() ? 'Switch to light theme' : 'Switch to dark theme'
              "
              (click)="toggleTheme()"
            >
              {{ dark() ? "☾" : "☀" }}
            </button>
            <button type="button" class="sign-out" (click)="signOut()">
              {{ copy().signOutTitle }}
            </button>
            @if (inboxOpen()) {
              <div class="notif-panel" (click)="$event.stopPropagation()">
                <div class="notif-head">
                  <span>{{ copy().notificationsTitle }}</span>
                  <button
                    type="button"
                    class="linkish"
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
                  fragment="inbox"
                  (click)="inboxOpen.set(false)"
                >
                  {{ copy().notificationsViewAll }}
                </a>
              </div>
            }
          </div>
        </header>
        <div class="banner" [class.slim]="!home()">
          <div class="banner-dots" aria-hidden="true"></div>
          <div class="banner-inner">
            @if (home()) {
              <div class="hero-stack">
                <a routerLink="/" class="wordmark">
                  @if (copy().logoUrl) {
                    <img [src]="copy().logoUrl!" [alt]="copy().companyName" />
                  } @else {
                    {{ copy().logoText }}
                  }
                </a>
                @if (copy().showSearch) {
                  <h1>Search the knowledge base for answers.</h1>
                  <button
                    type="button"
                    class="search-trigger"
                    (click)="search.show()"
                  >
                    <svg
                      aria-hidden="true"
                      viewBox="0 0 20 20"
                      fill="none"
                      width="17"
                      height="17"
                    >
                      <path
                        d="m17.5 17.5-3.5-3.5m1.667-4.167a5.833 5.833 0 1 1-11.667 0 5.833 5.833 0 0 1 11.667 0Z"
                        stroke="#888a8b"
                        stroke-width="1.5"
                        stroke-linecap="round"
                        stroke-linejoin="round"
                      />
                    </svg>
                    <span class="grow">Find answers</span>
                    <span class="kbd-row">
                      <kbd>⌘</kbd>
                      <kbd>K</kbd>
                    </span>
                  </button>
                }
              </div>
            } @else {
              <div class="slim-row">
                <a routerLink="/" class="wordmark">
                  @if (copy().logoUrl) {
                    <img [src]="copy().logoUrl!" [alt]="copy().companyName" />
                  } @else {
                    {{ copy().logoText }}
                  }
                </a>
                @if (copy().showSearch) {
                  <button
                    type="button"
                    class="search-trigger"
                    (click)="search.show()"
                  >
                    <svg
                      aria-hidden="true"
                      viewBox="0 0 20 20"
                      fill="none"
                      width="15"
                      height="15"
                    >
                      <path
                        d="m17.5 17.5-3.5-3.5m1.667-4.167a5.833 5.833 0 1 1-11.667 0 5.833 5.833 0 0 1 11.667 0Z"
                        stroke="rgba(255,255,255,0.65)"
                        stroke-width="1.5"
                        stroke-linecap="round"
                        stroke-linejoin="round"
                      />
                    </svg>
                    <span class="grow">Search the knowledge base</span>
                    <span class="kbd-row"><kbd>⌘K</kbd></span>
                  </button>
                }
              </div>
            }
          </div>
        </div>
        <div class="page-wrap">
          <router-outlet />
        </div>
        <kb-search-modal />
      } @else {
        <router-outlet />
      }
    }
    <kb-toasts />
  `,
})
export class AppComponent {
  readonly tenant = inject(TenantStore);
  readonly session = inject(SessionStore);
  readonly inbox = inject(InboxStore);
  readonly search = inject(SearchOverlay);
  private readonly router = inject(Router);
  readonly inboxOpen = signal(false);
  readonly relativeWhen = relativeWhen;
  readonly copy = this.tenant.copy;

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map((event) => event.urlAfterRedirects),
      startWith(this.router.url),
    ),
    { initialValue: this.router.url },
  );

  readonly home = computed(() => {
    const path = this.url().split("?")[0];
    return path === "/" || path === "";
  });

  readonly dark = computed(() => {
    const mode = this.tenant.mode();
    if (mode === "dark") return true;
    if (mode === "light") return false;
    return window.matchMedia("(prefers-color-scheme: dark)").matches;
  });

  constructor() {
    void this.session.ensure();
  }

  toggleTheme(): void {
    this.tenant.choose(this.dark() ? "light" : "dark");
  }

  toggleInbox(event: Event): void {
    event.stopPropagation();
    this.inboxOpen.update((open) => !open);
  }

  inboxRoute(href: string | null | undefined): string | null {
    return href?.startsWith("/") && !href.startsWith("//") ? href : null;
  }

  openInboxItem(id: string): void {
    void this.inbox.markRead(id);
    this.inboxOpen.set(false);
  }

  async signOut(): Promise<void> {
    this.inboxOpen.set(false);
    await this.session.signOut();
    await this.router.navigateByUrl("/login");
  }

  @HostListener("document:click")
  closeInbox(): void {
    this.inboxOpen.set(false);
  }
}
