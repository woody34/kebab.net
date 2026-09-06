import { Component, DestroyRef, inject, signal } from "@angular/core";
import { ApiService, describeError, isCancelled, toastFailure } from "../api";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TenantStore } from "../tenant";
import { RequestScope } from "../shared/request-scope";
import { ToastStore } from "../shared/toast";
import { isAllowedImage } from "../shared/image-file";
import { DataCache } from "../data-cache";
import { AutoGrowDirective } from "../shared/auto-grow.directive";

interface AppearanceOverlay {
  companyName?: string | null;
  logoObjectKey?: string | null;
  knowledgeBaseNavTitle?: string | null;
  reviewNavTitle?: string | null;
  feedbackNavTitle?: string | null;
  settingsNavTitle?: string | null;
  controlNavTitle?: string | null;
  signOutTitle?: string | null;
  notificationsTitle?: string | null;
  notificationsEmpty?: string | null;
  notificationsMarkAll?: string | null;
  notificationsViewAll?: string | null;
  knowledgeBaseTitle?: string | null;
  knowledgeBaseLede?: string | null;
  reviewTitle?: string | null;
  reviewLede?: string | null;
  feedbackTitle?: string | null;
  feedbackLede?: string | null;
  settingsTitle?: string | null;
  settingsLede?: string | null;
  showKnowledgeBaseNav?: boolean | null;
  showSideNav?: boolean | null;
  showSaved?: boolean | null;
  showSearch?: boolean | null;
  showStale?: boolean | null;
}

interface AppearanceEditor {
  overlay: AppearanceOverlay;
  resolved: Record<string, unknown>;
}

type ControlSurface =
  "brand" | "knowledgeBase" | "review" | "feedback" | "settings" | "control";

@Component({
  selector: "kb-control",
  imports: [AutoGrowDirective, StatusBlockComponent],
  template: `
    <main id="kb-main" class="wide">
      <div class="page-head">
        <div>
          <h1 class="page-title">{{ tenant.copy().controlNavTitle }}</h1>
          <p class="page-lede">
            Pick a page in the preview toolbar to edit it. Empty fields keep the
            compiled default.
          </p>
        </div>
      </div>
      @if (error()) {
        <p class="notice" role="alert">
          {{ error() }}
          <button type="button" class="linkish" (click)="error.set(null)">
            Dismiss
          </button>
        </p>
      }
      @if (saved()) {
        <p class="page-lede">Saved.</p>
      }
      @if (loading()) {
        <kb-status kind="loading" title="Loading appearance" />
      } @else {
        <form class="control-stage glass" (submit)="save($event)">
          <header class="control-chrome">
            <span class="control-eyebrow" aria-hidden="true">PREVIEW</span>
            <button
              type="button"
              class="control-wordmark"
              [class.active]="tab() === 'brand'"
              [attr.aria-expanded]="tab() === 'brand'"
              aria-controls="control-panel-brand"
              id="control-tab-brand"
              (click)="selectTab('brand')"
            >
              @if (tenant.copy().logoUrl) {
                <img
                  [src]="tenant.copy().logoUrl"
                  [alt]="tenant.copy().companyName"
                />
              } @else {
                <span class="brand-mark" aria-hidden="true"></span>
                {{ tenant.copy().companyName }}
              }
            </button>
            <nav class="control-chrome-nav" aria-label="Pages to edit">
              <label
                class="control-tab"
                [class.active]="tab() === 'knowledgeBase'"
              >
                <input
                  type="text"
                  name="knowledgeBaseNavTitle"
                  id="control-tab-knowledgeBase"
                  [value]="overlay().knowledgeBaseNavTitle ?? ''"
                  [placeholder]="tenant.copy().knowledgeBaseNavTitle"
                  aria-label="Knowledge base navigation label"
                  (focus)="selectTab('knowledgeBase')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'review'">
                <input
                  type="text"
                  name="reviewNavTitle"
                  id="control-tab-review"
                  [value]="overlay().reviewNavTitle ?? ''"
                  [placeholder]="tenant.copy().reviewNavTitle"
                  aria-label="Review navigation label"
                  (focus)="selectTab('review')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'feedback'">
                <input
                  type="text"
                  name="feedbackNavTitle"
                  id="control-tab-feedback"
                  [value]="overlay().feedbackNavTitle ?? ''"
                  [placeholder]="tenant.copy().feedbackNavTitle"
                  aria-label="Feedback navigation label"
                  (focus)="selectTab('feedback')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'settings'">
                <input
                  type="text"
                  name="settingsNavTitle"
                  id="control-tab-settings"
                  [value]="overlay().settingsNavTitle ?? ''"
                  [placeholder]="tenant.copy().settingsNavTitle"
                  aria-label="Settings navigation label"
                  (focus)="selectTab('settings')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'control'">
                <input
                  type="text"
                  name="controlNavTitle"
                  id="control-tab-control"
                  [value]="overlay().controlNavTitle ?? ''"
                  [placeholder]="tenant.copy().controlNavTitle"
                  aria-label="Control navigation label"
                  (focus)="selectTab('control')"
                />
              </label>
            </nav>
            <input
              class="control-sign-out"
              type="text"
              name="signOutTitle"
              [value]="overlay().signOutTitle ?? ''"
              [placeholder]="tenant.copy().signOutTitle"
              aria-label="Sign out label"
            />
          </header>

          <div
            class="control-canvas"
            id="control-panel-brand"
            role="group"
            aria-labelledby="control-tab-brand"
            [hidden]="tab() !== 'brand'"
          >
            <h2 class="group-label">Toolbar</h2>
            <p class="page-lede">
              Logo and company name in the floating toolbar. Notifications copy
              in the bell menu.
            </p>
            @if (tenant.copy().logoUrl) {
              <img
                class="logo-preview"
                [src]="tenant.copy().logoUrl"
                [alt]="tenant.copy().companyName"
              />
            }
            <label class="quiet control-upload">
              {{ busy() === "logo" ? "Uploading…" : "Upload logo" }}
              <input
                type="file"
                accept="image/png,image/jpeg,image/webp,image/svg+xml"
                hidden
                [disabled]="busy() !== null"
                (change)="uploadLogo($event)"
              />
            </label>
            <p class="page-lede">
              Stored in the object sidecar. PNG, JPEG, WebP, or SVG.
            </p>
            <label class="field">
              <span>Company name</span>
              <input
                name="companyName"
                [value]="overlay().companyName ?? ''"
                [placeholder]="tenant.copy().companyName"
              />
            </label>
            <aside
              class="pop notif-panel control-notif"
              aria-label="Notifications"
            >
              <div class="notif-head">
                <input
                  type="text"
                  name="notificationsTitle"
                  [value]="overlay().notificationsTitle ?? ''"
                  [placeholder]="tenant.copy().notificationsTitle"
                  aria-label="Notifications title"
                />
                <input
                  class="linkish-field"
                  type="text"
                  name="notificationsMarkAll"
                  [value]="overlay().notificationsMarkAll ?? ''"
                  [placeholder]="tenant.copy().notificationsMarkAll"
                  aria-label="Mark all notifications"
                />
              </div>
              <div class="notif-list">
                <input
                  type="text"
                  name="notificationsEmpty"
                  [value]="overlay().notificationsEmpty ?? ''"
                  [placeholder]="tenant.copy().notificationsEmpty"
                  aria-label="Empty notifications copy"
                />
              </div>
              <input
                class="notif-foot-field"
                type="text"
                name="notificationsViewAll"
                [value]="overlay().notificationsViewAll ?? ''"
                [placeholder]="tenant.copy().notificationsViewAll"
                aria-label="View all notifications"
              />
            </aside>
          </div>

          <div
            class="control-canvas"
            id="control-panel-knowledgeBase"
            role="group"
            aria-labelledby="control-tab-knowledgeBase"
            [hidden]="tab() !== 'knowledgeBase'"
          >
            <input
              class="ghost-title"
              type="text"
              name="knowledgeBaseTitle"
              [value]="overlay().knowledgeBaseTitle ?? ''"
              [placeholder]="tenant.copy().knowledgeBaseTitle"
              aria-label="Knowledge base title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              name="knowledgeBaseLede"
              rows="2"
              [placeholder]="tenant.copy().knowledgeBaseLede"
              aria-label="Knowledge base lede"
              >{{ overlay().knowledgeBaseLede ?? "" }}</textarea>
            <div class="segmented" aria-hidden="true">
              <button type="button" class="active" tabindex="-1">All</button>
              <button type="button" tabindex="-1">Saved</button>
            </div>
            <h2 class="group-label">Listing chrome</h2>
            <p class="page-lede">
              Choose which pieces of the published listing readers see.
            </p>
            <label class="consent">
              <input
                type="checkbox"
                name="showKnowledgeBaseNav"
                [checked]="flag('showKnowledgeBaseNav')"
              />
              <span class="check" aria-hidden="true">
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              </span>
              <span>Show the knowledge base item in the top nav</span>
            </label>
            <label class="consent">
              <input
                type="checkbox"
                name="showSideNav"
                [checked]="flag('showSideNav')"
              />
              <span class="check" aria-hidden="true">
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              </span>
              <span>Show the category side nav</span>
            </label>
            <label class="consent">
              <input
                type="checkbox"
                name="showSaved"
                [checked]="flag('showSaved')"
              />
              <span class="check" aria-hidden="true">
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              </span>
              <span>Show the Saved filter</span>
            </label>
            <label class="consent">
              <input
                type="checkbox"
                name="showSearch"
                [checked]="flag('showSearch')"
              />
              <span class="check" aria-hidden="true">
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              </span>
              <span>Show search (toolbar and ⌘K)</span>
            </label>
            <label class="consent">
              <input
                type="checkbox"
                name="showStale"
                [checked]="flag('showStale')"
              />
              <span class="check" aria-hidden="true">
                <svg
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12.5l4.5 4.5L19 7.5" />
                </svg>
              </span>
              <span>Show stale chips</span>
            </label>
          </div>

          <div
            class="control-canvas"
            id="control-panel-review"
            role="group"
            aria-labelledby="control-tab-review"
            [hidden]="tab() !== 'review'"
          >
            <div class="page-head" style="margin: 0">
              <div style="flex: 1; min-width: 240px">
                <input
                  class="ghost-title review"
                  type="text"
                  name="reviewTitle"
                  [value]="overlay().reviewTitle ?? ''"
                  [placeholder]="tenant.copy().reviewTitle"
                  aria-label="Review title"
                />
                <textarea
                  kbAutoGrow
                  class="ghost-lede"
                  name="reviewLede"
                  rows="2"
                  [placeholder]="tenant.copy().reviewLede"
                  aria-label="Review lede"
                  >{{ overlay().reviewLede ?? "" }}</textarea>
              </div>
              <div class="counts" aria-hidden="true">
                <span class="chip">In review</span>
                <span class="chip ok">Awaiting publish</span>
              </div>
            </div>
          </div>

          <div
            class="control-canvas"
            id="control-panel-feedback"
            role="group"
            aria-labelledby="control-tab-feedback"
            [hidden]="tab() !== 'feedback'"
          >
            <input
              class="ghost-title"
              type="text"
              name="feedbackTitle"
              [value]="overlay().feedbackTitle ?? ''"
              [placeholder]="tenant.copy().feedbackTitle"
              aria-label="Feedback title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              name="feedbackLede"
              rows="2"
              [placeholder]="tenant.copy().feedbackLede"
              aria-label="Feedback lede"
              >{{ overlay().feedbackLede ?? "" }}</textarea>
          </div>

          <div
            class="control-canvas"
            id="control-panel-settings"
            role="group"
            aria-labelledby="control-tab-settings"
            [hidden]="tab() !== 'settings'"
          >
            <input
              class="ghost-title"
              type="text"
              name="settingsTitle"
              [value]="overlay().settingsTitle ?? ''"
              [placeholder]="tenant.copy().settingsTitle"
              aria-label="Settings title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              name="settingsLede"
              rows="2"
              [placeholder]="tenant.copy().settingsLede"
              aria-label="Settings lede"
              >{{ overlay().settingsLede ?? "" }}</textarea>
            <section
              class="surface-card pad glass flat control-mock-card"
              aria-hidden="true"
            >
              <h2>Profile</h2>
              <p class="page-lede">Reviewer identity lives on Settings.</p>
            </section>
            <section
              class="surface-card pad glass flat control-mock-card"
              aria-hidden="true"
            >
              <h2>Appearance</h2>
              <p class="page-lede">Light and Dark stay a per-device choice.</p>
            </section>
          </div>

          <div
            class="control-canvas"
            id="control-panel-control"
            role="group"
            aria-labelledby="control-tab-control"
            [hidden]="tab() !== 'control'"
          >
            <h1 class="page-title">{{ tenant.copy().controlNavTitle }}</h1>
            <p class="page-lede">
              This page uses the Control nav label as its title. Edit that label
              in the mock header.
            </p>
          </div>

          <div class="form-foot">
            <button type="submit" class="primary" [disabled]="busy() !== null">
              {{
                busy() === "save"
                  ? "Saving…"
                  : busy() === "logo"
                    ? "Uploading…"
                    : "Save appearance"
              }}
            </button>
          </div>
        </form>
      }
    </main>
  `,
})
export class ControlPage {
  readonly tenant = inject(TenantStore);
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly uploads = new RequestScope(inject(DestroyRef));
  private readonly control = inject(DataCache).scope("control");
  readonly overlay = signal<AppearanceOverlay>({});
  readonly error = signal<string | null>(null);
  readonly saved = signal(false);
  readonly loading = signal(true);
  readonly busy = signal<string | null>(null);
  readonly tab = signal<ControlSurface>("knowledgeBase");

  constructor() {
    void this.load();
  }

  selectTab(surface: ControlSurface): void {
    this.tab.set(surface);
  }

  flag(
    key:
      | "showKnowledgeBaseNav"
      | "showSideNav"
      | "showSaved"
      | "showSearch"
      | "showStale",
  ): boolean {
    const overlay = this.overlay()[key];
    if (typeof overlay === "boolean") {
      return overlay;
    }
    return this.tenant.copy()[key] !== false;
  }

  async save(event: Event): Promise<void> {
    event.preventDefault();
    if (this.busy() !== null) {
      return;
    }
    const form = new FormData(event.target as HTMLFormElement);
    this.busy.set("save");
    this.saved.set(false);
    try {
      // Text left at the shown default is stored as unset, so a tenant that
      // never customised it keeps following the product copy when it changes.
      const text = (form: FormData, name: string): string | null => {
        const value = fieldText(form, name);
        const copy = this.tenant.copy() as Record<string, unknown>;
        return value !== null && copy[name] === value ? null : value;
      };
      const editor = await this.api.put<AppearanceEditor>(
        "/api/control/appearance",
        {
          companyName: text(form, "companyName"),
          knowledgeBaseNavTitle: text(form, "knowledgeBaseNavTitle"),
          reviewNavTitle: text(form, "reviewNavTitle"),
          feedbackNavTitle: text(form, "feedbackNavTitle"),
          settingsNavTitle: text(form, "settingsNavTitle"),
          controlNavTitle: text(form, "controlNavTitle"),
          signOutTitle: text(form, "signOutTitle"),
          notificationsTitle: text(form, "notificationsTitle"),
          notificationsEmpty: text(form, "notificationsEmpty"),
          notificationsMarkAll: text(form, "notificationsMarkAll"),
          notificationsViewAll: text(form, "notificationsViewAll"),
          knowledgeBaseTitle: text(form, "knowledgeBaseTitle"),
          knowledgeBaseLede: text(form, "knowledgeBaseLede"),
          reviewTitle: text(form, "reviewTitle"),
          reviewLede: text(form, "reviewLede"),
          feedbackTitle: text(form, "feedbackTitle"),
          feedbackLede: text(form, "feedbackLede"),
          settingsTitle: text(form, "settingsTitle"),
          settingsLede: text(form, "settingsLede"),
          showKnowledgeBaseNav: form.get("showKnowledgeBaseNav") === "on",
          showSideNav: form.get("showSideNav") === "on",
          showSaved: form.get("showSaved") === "on",
          showSearch: form.get("showSearch") === "on",
          showStale: form.get("showStale") === "on",
          logoObjectKey: this.overlay().logoObjectKey ?? null,
        },
      );
      this.overlay.set(editor.overlay);
      this.control.put("/api/control/appearance", editor);
      await this.tenant.reload();
      this.saved.set(true);
      this.toasts.success("Appearance saved.");
    } catch (cause) {
      toastFailure(this.toasts, cause);
    } finally {
      this.busy.set(null);
    }
  }

  async uploadLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = "";
    if (!file || this.busy() !== null) {
      return;
    }
    if (file.size > 2 * 1024 * 1024) {
      this.toasts.error("Logo is too large.");
      return;
    }
    if (!isAllowedImage(file, ["png", "jpg", "jpeg", "webp", "svg"])) {
      this.toasts.error("Logo must be png, jpeg, webp, or svg.");
      return;
    }
    const body = new FormData();
    body.append("logo", file);
    const signal = this.uploads.signal();
    this.busy.set("logo");
    try {
      const editor = await this.api.post<AppearanceEditor>(
        "/api/control/logo",
        body,
        { signal },
      );
      this.overlay.set(editor.overlay);
      this.control.put("/api/control/appearance", editor);
      await this.tenant.reload();
      this.saved.set(true);
      this.toasts.success("Logo updated.");
    } catch (cause) {
      if (isCancelled(cause)) {
        return;
      }
      toastFailure(this.toasts, cause);
    } finally {
      this.busy.set(null);
    }
  }

  private async load(): Promise<void> {
    const cached = this.control.peek<AppearanceEditor>(
      "/api/control/appearance",
    );
    if (cached) {
      this.overlay.set(cached.value.overlay ?? {});
      this.loading.set(false);
      if (cached.fresh) {
        return;
      }
    } else {
      this.loading.set(true);
    }
    try {
      const editor = await this.control.get<AppearanceEditor>(
        "/api/control/appearance",
      );
      this.overlay.set(editor.overlay ?? {});
    } catch (cause) {
      this.error.set(describeError(cause));
    } finally {
      this.loading.set(false);
    }
  }
}

function fieldText(form: FormData, name: string): string | null {
  const value = String(form.get(name) ?? "").trim();
  return value.length ? value : null;
}
