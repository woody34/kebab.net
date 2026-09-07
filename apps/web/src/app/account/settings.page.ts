import {
  Component,
  DestroyRef,
  afterRenderEffect,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import {
  FormField,
  form,
  maxLength,
  required,
  submit,
} from "@angular/forms/signals";
import { AvatarComponent } from "../shared/avatar.component";
import { runExclusive } from "../shared/busy";
import { RequestScope } from "../shared/request-scope";
import { StatusBlockComponent } from "../shared/status-block.component";
import { ToastStore } from "../shared/toast.service";
import { isAllowedImage } from "../shared/image-file";
import { InboxStore } from "../inbox.service";
import { relativeWhen } from "../models";
import { ProfileStore } from "../profile.service";
import { SessionStore } from "../session.service";
import { TenantStore } from "../tenant.service";
import { Router, RouterLink } from "@angular/router";
import { SKIP_VIEW_TRANSITION } from "../shared/view-transitions.service";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import { AutoGrowDirective } from "../shared/auto-grow.directive";
import { BusyButtonComponent } from "../shared/busy-button.component";
import { CheckboxComponent } from "../shared/checkbox.component";
import { IconComponent } from "../shared/icon.component";
import { AgentAccess } from "../agent/agent-access.service";

@Component({
  selector: "kb-settings",
  imports: [
    AutoGrowDirective,
    AvatarComponent,
    RouterLink,
    StatusBlockComponent,
    SlideIndicatorDirective,
    BusyButtonComponent,
    CheckboxComponent,
    FormField,
    IconComponent,
  ],
  template: `
    <main id="kb-main" class="narrower">
      <div class="page-head">
        <div>
          <h1 class="page-title">{{ tenant.copy().settingsTitle }}</h1>
          <p class="page-lede">
            {{ tenant.copy().settingsLede }}
          </p>
        </div>
      </div>
      @if (profiles.error(); as message) {
        <kb-status kind="error" [title]="message" />
      }
      <section
        id="profile"
        class="surface-card pad glass"
        [class.attention]="attention() === 'profile'"
        (animationend)="attention.set(null)"
      >
        <h2>Profile</h2>
        @if (profiles.loading()) {
          <kb-status kind="loading" title="Loading your profile" />
        } @else {
          <p class="page-lede">
            The identity credited on articles you review &amp; approve. Shown to
            readers only with your consent below.
          </p>
          <form
            (submit)="saveProfile($event)"
            [attr.aria-busy]="busy() !== null"
          >
            <div class="photo-row" style="margin-top: 20px">
              <kb-avatar
                [photoUrl]="profile()?.photoUrl"
                [name]="profile()?.displayName ?? session.displayName()"
              />
              <div>
                <label class="quiet" style="cursor: pointer">
                  Change photo
                  <input
                    type="file"
                    accept="image/png,image/jpeg,image/webp"
                    hidden
                    [disabled]="busy() !== null"
                    (change)="uploadPhoto($event)"
                  />
                </label>
                <p class="page-lede">
                  {{
                    busy() === "photo"
                      ? "Uploading photo…"
                      : "PNG, JPEG, or WebP up to 2MB."
                  }}
                </p>
              </div>
            </div>
            <div class="field-grid">
              <label class="field">
                <span>Display name</span>
                <input [formField]="profileForm.displayName" />
              </label>
              <label class="field">
                <span>Title <em>(optional)</em></span>
                <input [formField]="profileForm.title" />
              </label>
            </div>
            <label class="field" style="margin-top: 14px">
              <span>Credentials <em>(optional)</em></span>
              <input
                placeholder="e.g. RN, MD"
                [formField]="profileForm.credentials"
              />
            </label>
            <label class="field" style="margin-top: 14px">
              <span>Short bio <em>(optional)</em></span>
              <textarea
                kbAutoGrow
                rows="3"
                placeholder="A sentence or two readers will see on your byline"
                [formField]="profileForm.bio"
              ></textarea>
              <span class="phi-note"
                >Do not enter PHI or patient information.</span
              >
            </label>
            <label kbCheckbox [formField]="profileForm.displayConsent">
              <strong>
                Show my name and photo on articles I review &amp; approve
              </strong>
              <span class="page-lede">
                When off, your identity is never shown on a byline.
              </span>
            </label>
            <div class="form-foot">
              @if (savedAt()) {
                <span class="page-lede"
                  >Saved {{ relativeWhen(savedAt()) }}</span
                >
              }
              <button
                kbBusyButton
                type="submit"
                class="primary"
                key="save"
                [busy]="busy()"
                idle="Save profile"
                active="Saving…"
              ></button>
            </div>
          </form>
        }
      </section>
      <section
        id="appearance"
        class="surface-card pad glass card-gap"
        [class.attention]="attention() === 'appearance'"
        (animationend)="attention.set(null)"
      >
        <h2>Appearance</h2>
        <p class="page-lede">
          Theme for this device. Printing always uses the light palette.
        </p>
        <div
          class="segmented"
          kbSlideIndicator="button.active"
          style="margin-top: 16px"
        >
          <button
            type="button"
            [class.active]="tenant.mode() === 'light'"
            (click)="tenant.choose('light')"
          >
            Light
          </button>
          <button
            type="button"
            [class.active]="tenant.mode() === 'dark'"
            (click)="tenant.choose('dark')"
          >
            Dark
          </button>
          <button
            type="button"
            [class.active]="tenant.mode() === 'system'"
            (click)="tenant.choose('system')"
          >
            System
          </button>
        </div>
      </section>
      <section
        id="inbox"
        class="surface-card pad glass card-gap"
        [class.attention]="attention() === 'inbox'"
        (animationend)="attention.set(null)"
      >
        <h2>Notifications</h2>
        @if (inbox.loading()) {
          <kb-status kind="loading" title="Loading notifications" />
        } @else if (inbox.items().length === 0) {
          <kb-status
            kind="empty"
            layout="list"
            [title]="tenant.copy().notificationsEmpty"
            lede="Publish events and article-request updates appear here."
          />
        } @else {
          @for (item of inbox.items(); track item.id) {
            <article class="list-row inbox-row">
              <div>
                <strong>
                  @if (inboxRoute(item.href); as link) {
                    <a [routerLink]="link">{{ item.title }}</a>
                  } @else {
                    {{ item.title }}
                  }
                </strong>
                <p class="page-lede">{{ item.body }}</p>
              </div>
              @if (!item.readAt) {
                <button
                  type="button"
                  class="quiet"
                  (click)="inbox.markRead(item.id)"
                >
                  Mark read
                </button>
              }
            </article>
          }
        }
      </section>
      <section
        id="agent"
        class="surface-card pad glass card-gap"
        [class.attention]="attention() === 'agent'"
        (animationend)="attention.set(null)"
      >
        <h2>Agent access</h2>
        <p class="page-lede">
          Let an AI agent in your browser work this app for you: search and open
          articles, walk you through steps, ask the assistant, and handle your
          settings. Anything that changes shared data asks you first, and every
          call is listed here.
        </p>
        <label
          kbCheckbox
          name="agentAccess"
          [checked]="agent.enabled()"
          (checkedChange)="agent.setEnabled($event)"
          style="margin-top: 14px"
        >
          <strong>Allow browser agents to use this app</strong>
        </label>
        <p class="agent-support" [class.is-off]="!agent.supported">
          @if (agent.supported) {
            <kb-icon name="check" [size]="14" />
            Your browser supports WebMCP.
          } @else if (agent.enabled()) {
            Turned on, but this browser has no agent yet. Tools appear as soon
            as one does: Chrome 146 or newer with WebMCP enabled in
            chrome://flags.
          } @else {
            This browser has no agent yet. It needs Chrome 146 or newer with
            WebMCP enabled in chrome://flags; the choice is saved either way.
          }
        </p>
        @if (agent.enabled() && agent.supported) {
          <h3 class="agent-subhead">Available right now</h3>
          @if (agent.exposed().length === 0) {
            <p class="page-lede">No tools on this page.</p>
          } @else {
            <ul class="agent-tools">
              @for (tool of agent.exposed(); track tool.name) {
                <li
                  class="agent-tool"
                  [class.is-readonly]="tool.readOnly"
                  [class.asks]="tool.asks"
                  [title]="tool.description"
                >
                  <code>{{ tool.name }}</code>
                  @if (tool.asks) {
                    <span class="agent-tool-tag">asks first</span>
                  } @else if (tool.readOnly) {
                    <span class="agent-tool-tag">read only</span>
                  }
                </li>
              }
            </ul>
          }
          <h3 class="agent-subhead">Recent activity</h3>
          @if (agent.activity().length === 0) {
            <p class="page-lede">Nothing yet.</p>
          } @else {
            <ol class="agent-log">
              @for (entry of agent.activity(); track entry.at + entry.tool) {
                <li [class.is-error]="!entry.ok">
                  <code>{{ entry.tool }}</code>
                  <span class="agent-log-summary">{{ entry.summary }}</span>
                  <time [attr.datetime]="entry.at">{{
                    relativeWhen(entry.at)
                  }}</time>
                </li>
              }
            </ol>
          }
        }
      </section>
    </main>
  `,
})
export class SettingsPage {
  readonly session = inject(SessionStore);
  readonly agent = inject(AgentAccess);
  readonly tenant = inject(TenantStore);
  readonly inbox = inject(InboxStore);
  private readonly toasts = inject(ToastStore);
  private readonly uploads = new RequestScope(inject(DestroyRef));
  readonly profiles = inject(ProfileStore);
  readonly profile = this.profiles.profile;
  private readonly router = inject(Router);
  /** Section to bring into view and pulse once (`?focus=inbox`). */
  readonly focus = input<string>();
  /** Section currently running its one-shot attention animation. */
  readonly attention = signal<string | null>(null);
  readonly savedAt = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  constructor() {
    // Seed the editor from whatever the store last read. Untouched only: a
    // refresh that lands while someone is typing must not overwrite them.
    effect(() => {
      const stored = this.profiles.profile();
      if (!stored || untracked(() => this.profileForm().dirty())) {
        return;
      }

      untracked(() =>
        this.profileModel.set({
          displayName: stored.displayName ?? this.session.displayName(),
          title: stored.title ?? "",
          credentials: stored.credentials ?? "",
          bio: stored.bio ?? "",
          displayConsent: stored.displayConsent === true,
        }),
      );
    });

    afterRenderEffect(() => {
      const target = this.focus();
      if (!target) {
        return;
      }
      untracked(() => this.spotlight(target));
    });
  }

  /**
   * Scroll the requested section into view and pulse it once the page
   * transition has settled, then drop `?focus=` so a reload or back
   * navigation does not replay it.
   */
  private spotlight(id: string): void {
    const section = document.getElementById(id);
    if (!section) {
      return;
    }
    setTimeout(() => {
      section.scrollIntoView({ behavior: "smooth", block: "center" });
      this.attention.set(id);
    }, 360);
    void this.router.navigate([], {
      queryParams: { focus: null },
      queryParamsHandling: "merge",
      replaceUrl: true,
      info: SKIP_VIEW_TRANSITION,
    });
  }

  inboxRoute(href: string | null | undefined): string | null {
    return href?.startsWith("/") && !href.startsWith("//") ? href : null;
  }

  /**
   * The edited copy. Seeded from the stored profile whenever one arrives and
   * the reader has not started typing, so a background refresh cannot pull
   * text out from under them mid-edit.
   */
  readonly profileModel = signal({
    displayName: "",
    title: "",
    credentials: "",
    bio: "",
    displayConsent: false,
  });

  /** Mirrors the caps in HumanLimits, so the refusal happens before the request. */
  readonly profileForm = form(this.profileModel, (path) => {
    required(path.displayName, { message: "A display name is required" });
    maxLength(path.displayName, 500);
    maxLength(path.title, 500);
    maxLength(path.credentials, 500);
    maxLength(path.bio, 10_000);
  });

  async saveProfile(event: Event): Promise<void> {
    event.preventDefault();
    await runExclusive(this.busy, "save", async () => {
      // submit() runs the schema first and refuses when a field is invalid, so
      // the length caps the API enforces are answered here rather than by a
      // round trip that comes back 400.
      await submit(this.profileForm, async (form) => {
        const edited = form().value();
        const saved = await this.profiles.save({
          displayName: edited.displayName,
          title: edited.title || null,
          credentials: edited.credentials || null,
          bio: edited.bio || null,
          displayConsent: edited.displayConsent,
        });
        if (saved) {
          this.savedAt.set(new Date().toISOString());
        }
      });
    });
  }

  async uploadPhoto(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = "";
    if (!file) return;
    if (file.size > 2 * 1024 * 1024) {
      this.toasts.error("Photo is too large.");
      return;
    }
    if (!isAllowedImage(file, ["png", "jpg", "jpeg", "webp"])) {
      this.toasts.error("Photo must be png, jpeg, or webp.");
      return;
    }
    const signal = this.uploads.signal();
    await runExclusive(this.busy, "photo", async () => {
      if (await this.profiles.uploadPhoto(file, signal)) {
        this.savedAt.set(new Date().toISOString());
      }
    });
  }
}
