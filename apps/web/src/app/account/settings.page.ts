import {
  Component,
  DestroyRef,
  afterRenderEffect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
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
      <section class="surface-card pad glass">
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
                <input
                  name="displayName"
                  [value]="profile()?.displayName ?? session.displayName()"
                />
              </label>
              <label class="field">
                <span>Title <em>(optional)</em></span>
                <input name="title" [value]="profile()?.title ?? ''" />
              </label>
            </div>
            <label class="field" style="margin-top: 14px">
              <span>Credentials <em>(optional)</em></span>
              <input
                name="credentials"
                placeholder="e.g. RN, MD"
                [value]="profile()?.credentials ?? ''"
              />
            </label>
            <label class="field" style="margin-top: 14px">
              <span>Short bio <em>(optional)</em></span>
              <textarea
                kbAutoGrow
                name="bio"
                rows="3"
                placeholder="A sentence or two readers will see on your byline"
                >{{ profile()?.bio ?? "" }}</textarea>
              <span class="phi-note"
                >Do not enter PHI or patient information.</span
              >
            </label>
            <label
              kbCheckbox
              name="displayConsent"
              [checked]="profile()?.displayConsent === true"
            >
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
      <section class="surface-card pad glass card-gap">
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
    </main>
  `,
})
export class SettingsPage {
  readonly session = inject(SessionStore);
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

  async saveProfile(event: Event): Promise<void> {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
    await runExclusive(this.busy, "save", async () => {
      const saved = await this.profiles.save({
        displayName: String(form.get("displayName") ?? ""),
        title: String(form.get("title") ?? "") || null,
        credentials: String(form.get("credentials") ?? "") || null,
        bio: String(form.get("bio") ?? "") || null,
        displayConsent: form.get("displayConsent") === "on",
      });
      if (saved) {
        this.savedAt.set(new Date().toISOString());
      }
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
