import { Component, inject, signal } from "@angular/core";
import { ApiService, describeError } from "../api";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TenantStore } from "../tenant";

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

@Component({
  selector: "kb-control",
  imports: [StatusBlockComponent],
  template: `
    <main class="narrower">
      <h1 class="page-title">{{ tenant.copy().controlNavTitle }}</h1>
      <p class="page-lede">
        Override labels, chrome, and the logo for this knowledge base. Empty
        fields keep the compiled default.
      </p>
      @if (error()) {
        <p class="error">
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
        <section class="surface-card pad">
          <h2>Logo</h2>
          <p class="page-lede">
            Stored in the object plugin. PNG, JPEG, WebP, or SVG.
          </p>
          @if (tenant.copy().logoUrl) {
            <img
              class="logo-preview"
              [src]="tenant.copy().logoUrl"
              [alt]="tenant.copy().companyName"
            />
          }
          <label class="quiet" style="display: inline-block; cursor: pointer">
            {{ busy() === "logo" ? "Uploading…" : "Upload logo" }}
            <input
              type="file"
              accept="image/png,image/jpeg,image/webp,image/svg+xml"
              hidden
              [disabled]="busy() !== null"
              (change)="uploadLogo($event)"
            />
          </label>
        </section>
        <form
          class="surface-card pad"
          style="margin-top: 16px"
          (submit)="save($event)"
        >
          <h2>Company</h2>
          <label class="field">
            <span>Company name</span>
            <input name="companyName" [value]="overlay().companyName ?? ''" />
          </label>
          <h2 style="margin-top: 24px">Navigation</h2>
          <div class="field-grid">
            <label class="field">
              <span>Knowledge base</span>
              <input
                name="knowledgeBaseNavTitle"
                [value]="overlay().knowledgeBaseNavTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Review</span>
              <input
                name="reviewNavTitle"
                [value]="overlay().reviewNavTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Feedback</span>
              <input
                name="feedbackNavTitle"
                [value]="overlay().feedbackNavTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Settings</span>
              <input
                name="settingsNavTitle"
                [value]="overlay().settingsNavTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Control</span>
              <input
                name="controlNavTitle"
                [value]="overlay().controlNavTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Sign out</span>
              <input
                name="signOutTitle"
                [value]="overlay().signOutTitle ?? ''"
              />
            </label>
          </div>
          <h2 style="margin-top: 24px">Notifications</h2>
          <div class="field-grid">
            <label class="field">
              <span>Title</span>
              <input
                name="notificationsTitle"
                [value]="overlay().notificationsTitle ?? ''"
              />
            </label>
            <label class="field">
              <span>Empty copy</span>
              <input
                name="notificationsEmpty"
                [value]="overlay().notificationsEmpty ?? ''"
              />
            </label>
            <label class="field">
              <span>Mark all</span>
              <input
                name="notificationsMarkAll"
                [value]="overlay().notificationsMarkAll ?? ''"
              />
            </label>
            <label class="field">
              <span>View all</span>
              <input
                name="notificationsViewAll"
                [value]="overlay().notificationsViewAll ?? ''"
              />
            </label>
          </div>
          <h2 style="margin-top: 24px">Page copy</h2>
          <label class="field">
            <span>Knowledge base title</span>
            <input
              name="knowledgeBaseTitle"
              [value]="overlay().knowledgeBaseTitle ?? ''"
            />
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Knowledge base lede</span>
            <textarea name="knowledgeBaseLede" rows="2">{{
              overlay().knowledgeBaseLede ?? ""
            }}</textarea>
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Review title</span>
            <input name="reviewTitle" [value]="overlay().reviewTitle ?? ''" />
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Review lede</span>
            <textarea name="reviewLede" rows="2">{{
              overlay().reviewLede ?? ""
            }}</textarea>
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Feedback title</span>
            <input
              name="feedbackTitle"
              [value]="overlay().feedbackTitle ?? ''"
            />
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Feedback lede</span>
            <textarea name="feedbackLede" rows="2">{{
              overlay().feedbackLede ?? ""
            }}</textarea>
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Settings title</span>
            <input
              name="settingsTitle"
              [value]="overlay().settingsTitle ?? ''"
            />
          </label>
          <label class="field" style="margin-top: 14px">
            <span>Settings lede</span>
            <textarea name="settingsLede" rows="2">{{
              overlay().settingsLede ?? ""
            }}</textarea>
          </label>
          <h2 style="margin-top: 24px">Knowledge base chrome</h2>
          <p class="page-lede">
            Choose which pieces of the published listing readers see.
          </p>
          <label class="consent">
            <input
              type="checkbox"
              name="showKnowledgeBaseNav"
              [checked]="flag('showKnowledgeBaseNav')"
            />
            <span>Show the knowledge base item in the top nav</span>
          </label>
          <label class="consent">
            <input
              type="checkbox"
              name="showSideNav"
              [checked]="flag('showSideNav')"
            />
            <span>Show the category side nav</span>
          </label>
          <label class="consent">
            <input
              type="checkbox"
              name="showSaved"
              [checked]="flag('showSaved')"
            />
            <span>Show the Saved filter</span>
          </label>
          <label class="consent">
            <input
              type="checkbox"
              name="showSearch"
              [checked]="flag('showSearch')"
            />
            <span>Show search (banner and ⌘K)</span>
          </label>
          <label class="consent">
            <input
              type="checkbox"
              name="showStale"
              [checked]="flag('showStale')"
            />
            <span>Show stale chips</span>
          </label>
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
  readonly overlay = signal<AppearanceOverlay>({});
  readonly error = signal<string | null>(null);
  readonly saved = signal(false);
  readonly loading = signal(true);
  readonly busy = signal<string | null>(null);

  constructor() {
    void this.load();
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
      await this.tenant.reload();
      this.saved.set(true);
    } catch (cause) {
      this.error.set(describeError(cause));
    } finally {
      this.busy.set(null);
    }
  }

  async uploadLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file || this.busy() !== null) {
      return;
    }
    const body = new FormData();
    body.append("logo", file);
    this.busy.set("logo");
    try {
      const editor = await this.api.post<AppearanceEditor>(
        "/api/control/logo",
        body,
      );
      this.overlay.set(editor.overlay);
      await this.tenant.reload();
      this.saved.set(true);
    } catch (cause) {
      this.error.set(describeError(cause));
    } finally {
      this.busy.set(null);
    }
  }

  private async load(): Promise<void> {
    this.loading.set(true);
    try {
      const editor = await this.api.get<AppearanceEditor>(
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

function text(form: FormData, name: string): string | null {
  const value = String(form.get(name) ?? "").trim();
  return value.length ? value : null;
}
