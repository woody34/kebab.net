import {
  Component,
  DestroyRef,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { FormField, form, maxLength, submit } from "@angular/forms/signals";
import { StatusBlockComponent } from "../shared/status-block.component";
import {
  BRANDING_DEFAULTS,
  COPY_KEYS,
  CopyKey,
  FLAG_KEYS,
  FlagKey,
  AppearanceOverlay,
  TenantStore,
} from "../tenant.service";
import { RequestScope } from "../shared/request-scope";
import { ToastStore } from "../shared/toast.service";
import { isAllowedImage } from "../shared/image-file";
import { AppearanceStore } from "./appearance-store.service";
import { AutoGrowDirective } from "../shared/auto-grow.directive";
import { runExclusive } from "../shared/busy";
import { BusyButtonComponent } from "../shared/busy-button.component";
import { CheckboxComponent } from "../shared/checkbox.component";

type ControlSurface =
  "brand" | "knowledgeBase" | "review" | "feedback" | "settings" | "control";

@Component({
  selector: "kb-control",
  imports: [
    AutoGrowDirective,
    StatusBlockComponent,
    BusyButtonComponent,
    CheckboxComponent,
    FormField,
  ],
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
      @if (!errorDismissed() && error(); as message) {
        <kb-status
          kind="error"
          [title]="message"
          dismissible
          (dismissed)="errorDismissed.set(true)"
        />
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
                  [formField]="appearanceForm.knowledgeBaseNavTitle"
                  id="control-tab-knowledgeBase"
                  [placeholder]="tenant.copy().knowledgeBaseNavTitle"
                  aria-label="Knowledge base navigation label"
                  (focus)="selectTab('knowledgeBase')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'review'">
                <input
                  type="text"
                  [formField]="appearanceForm.reviewNavTitle"
                  id="control-tab-review"
                  [placeholder]="tenant.copy().reviewNavTitle"
                  aria-label="Review navigation label"
                  (focus)="selectTab('review')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'feedback'">
                <input
                  type="text"
                  [formField]="appearanceForm.feedbackNavTitle"
                  id="control-tab-feedback"
                  [placeholder]="tenant.copy().feedbackNavTitle"
                  aria-label="Feedback navigation label"
                  (focus)="selectTab('feedback')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'settings'">
                <input
                  type="text"
                  [formField]="appearanceForm.settingsNavTitle"
                  id="control-tab-settings"
                  [placeholder]="tenant.copy().settingsNavTitle"
                  aria-label="Settings navigation label"
                  (focus)="selectTab('settings')"
                />
              </label>
              <label class="control-tab" [class.active]="tab() === 'control'">
                <input
                  type="text"
                  [formField]="appearanceForm.controlNavTitle"
                  id="control-tab-control"
                  [placeholder]="tenant.copy().controlNavTitle"
                  aria-label="Control navigation label"
                  (focus)="selectTab('control')"
                />
              </label>
            </nav>
            <input
              class="control-sign-out"
              type="text"
              [formField]="appearanceForm.signOutTitle"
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
                [formField]="appearanceForm.companyName"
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
                  [formField]="appearanceForm.notificationsTitle"
                  [placeholder]="tenant.copy().notificationsTitle"
                  aria-label="Notifications title"
                />
                <input
                  class="linkish-field"
                  type="text"
                  [formField]="appearanceForm.notificationsMarkAll"
                  [placeholder]="tenant.copy().notificationsMarkAll"
                  aria-label="Mark all notifications"
                />
              </div>
              <div class="notif-list">
                <input
                  type="text"
                  [formField]="appearanceForm.notificationsEmpty"
                  [placeholder]="tenant.copy().notificationsEmpty"
                  aria-label="Empty notifications copy"
                />
              </div>
              <input
                class="notif-foot-field"
                type="text"
                [formField]="appearanceForm.notificationsViewAll"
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
              [formField]="appearanceForm.knowledgeBaseTitle"
              [placeholder]="tenant.copy().knowledgeBaseTitle"
              aria-label="Knowledge base title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              [formField]="appearanceForm.knowledgeBaseLede"
              rows="2"
              [placeholder]="tenant.copy().knowledgeBaseLede"
              aria-label="Knowledge base lede"
            ></textarea>
            <div class="segmented" aria-hidden="true">
              <button type="button" class="active" tabindex="-1">All</button>
              <button type="button" tabindex="-1">Saved</button>
            </div>
            <h2 class="group-label">Listing chrome</h2>
            <p class="page-lede">
              Choose which pieces of the published listing readers see.
            </p>
            <label kbCheckbox [formField]="appearanceForm.showKnowledgeBaseNav">
              Show the knowledge base item in the top nav
            </label>
            <label kbCheckbox [formField]="appearanceForm.showSideNav">
              Show the category side nav
            </label>
            <label kbCheckbox [formField]="appearanceForm.showSaved">
              Show the Saved filter
            </label>
            <label kbCheckbox [formField]="appearanceForm.showSearch">
              Show search (toolbar and ⌘K)
            </label>
            <label kbCheckbox [formField]="appearanceForm.showStale">
              Show stale chips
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
                  [formField]="appearanceForm.reviewTitle"
                  [placeholder]="tenant.copy().reviewTitle"
                  aria-label="Review title"
                />
                <textarea
                  kbAutoGrow
                  class="ghost-lede"
                  [formField]="appearanceForm.reviewLede"
                  rows="2"
                  [placeholder]="tenant.copy().reviewLede"
                  aria-label="Review lede"
                ></textarea>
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
              [formField]="appearanceForm.feedbackTitle"
              [placeholder]="tenant.copy().feedbackTitle"
              aria-label="Feedback title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              [formField]="appearanceForm.feedbackLede"
              rows="2"
              [placeholder]="tenant.copy().feedbackLede"
              aria-label="Feedback lede"
            ></textarea>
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
              [formField]="appearanceForm.settingsTitle"
              [placeholder]="tenant.copy().settingsTitle"
              aria-label="Settings title"
            />
            <textarea
              kbAutoGrow
              class="ghost-lede"
              [formField]="appearanceForm.settingsLede"
              rows="2"
              [placeholder]="tenant.copy().settingsLede"
              aria-label="Settings lede"
            ></textarea>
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
            <button
              kbBusyButton
              type="submit"
              class="primary"
              key="save"
              [busy]="busy()"
              [idle]="busy() === 'logo' ? 'Uploading…' : 'Save appearance'"
              active="Saving…"
            ></button>
          </div>
        </form>
      }
    </main>
  `,
})
export class ControlPage {
  readonly tenant = inject(TenantStore);
  private readonly toasts = inject(ToastStore);
  private readonly uploads = new RequestScope(inject(DestroyRef));
  private readonly appearance = inject(AppearanceStore);
  readonly overlay = this.appearance.overlay;
  readonly error = this.appearance.error;
  readonly errorDismissed = signal(false);
  readonly loading = this.appearance.loading;
  readonly saved = signal(false);
  readonly busy = signal<string | null>(null);
  readonly tab = signal<ControlSurface>("knowledgeBase");

  constructor() {
    // Seed from the stored overlay once it lands, and only while the form is
    // untouched, so a refresh cannot overwrite an edit in progress. A flag
    // absent from the overlay follows the resolved copy, which is what the
    // checkbox used to compute on every read.
    effect(() => {
      const stored = this.overlay();
      if (untracked(() => this.appearanceForm().dirty())) {
        return;
      }

      untracked(() => {
        const model = emptyAppearance();
        for (const key of COPY_KEYS) {
          model[key] = stored[key] ?? "";
        }
        for (const key of FLAG_KEYS) {
          model[key] =
            typeof stored[key] === "boolean"
              ? stored[key]
              : this.tenant.copy()[key] !== false;
        }
        this.appearanceModel.set(model);
      });
    });
  }

  selectTab(surface: ControlSurface): void {
    this.tab.set(surface);
  }

  flag(key: FlagKey): boolean {
    const overlay = this.overlay()[key];
    if (typeof overlay === "boolean") {
      return overlay;
    }
    return this.tenant.copy()[key] !== false;
  }

  /**
   * The edited copy, one entry per tenant key. Seeded from the stored overlay
   * rather than the resolved copy: an empty box means "follow the product",
   * and the placeholder shows what that currently is.
   */
  readonly appearanceModel = signal(emptyAppearance());
  readonly appearanceForm = form(this.appearanceModel, (path) => {
    for (const key of COPY_KEYS) {
      maxLength(path[key], 500);
    }
  });

  async save(event: Event): Promise<void> {
    event.preventDefault();
    await runExclusive(this.busy, "save", async () => {
      this.saved.set(false);
      await submit(this.appearanceForm, async (edited) => {
        this.saved.set(
          await this.appearance.save(this.overlayFrom(edited().value())),
        );
      });
    });
  }

  /**
   * The model's keys are the tenant copy keys. A field left at the compiled
   * product default is stored as unset, so a tenant that never customised it
   * keeps following the product copy when that changes.
   *
   * The comparison is against the compiled default, not the resolved copy:
   * the resolved copy already has this tenant's overrides folded in, so
   * measuring against it read every override as "same as the default" and
   * cleared it on the next save of any other field.
   */
  private overlayFrom(edited: AppearanceModel): AppearanceOverlay {
    const overlay: AppearanceOverlay = {
      logoObjectKey: this.overlay().logoObjectKey ?? null,
    };
    for (const key of COPY_KEYS) {
      const value = edited[key].trim() || null;
      overlay[key] = value === BRANDING_DEFAULTS[key] ? null : value;
    }
    for (const key of FLAG_KEYS) {
      overlay[key] =
        edited[key] === BRANDING_DEFAULTS[key] ? null : edited[key];
    }
    return overlay;
  }

  async uploadLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = "";
    if (!file) {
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
    const signal = this.uploads.signal();
    await runExclusive(this.busy, "logo", async () => {
      if (await this.appearance.uploadLogo(file, signal)) {
        this.saved.set(true);
      }
    });
  }
}

/** The editable shape: every copy key as text, every flag as a boolean. */
type AppearanceModel = Record<CopyKey, string> & Record<FlagKey, boolean>;

function emptyAppearance(): AppearanceModel {
  const model = {} as AppearanceModel;
  for (const key of COPY_KEYS) {
    model[key] = "";
  }
  for (const key of FLAG_KEYS) {
    model[key] = true;
  }
  return model;
}
