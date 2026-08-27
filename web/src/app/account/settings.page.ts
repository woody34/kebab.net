import {
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, describeError, isCancelled, toastFailure } from "../api";
import { AvatarComponent } from "../shared/avatar.component";
import { runExclusive } from "../shared/busy";
import { RequestScope } from "../shared/request-scope";
import { StatusBlockComponent } from "../shared/status-block.component";
import { ToastStore } from "../shared/toast";
import { isAllowedImage } from "../shared/image-file";
import { InboxStore } from "../inbox";
import { relativeWhen } from "../models";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";
import { RouterLink } from "@angular/router";

interface Profile {
  displayName: string;
  title?: string | null;
  credentials?: string | null;
  bio?: string | null;
  photoUrl?: string | null;
  displayConsent: boolean;
}

@Component({
  selector: "kb-settings",
  imports: [AvatarComponent, RouterLink, StatusBlockComponent],
  template: `
    <main class="narrower">
      <h1 class="page-title">{{ tenant.copy().settingsTitle }}</h1>
      <p class="page-lede">
        {{ tenant.copy().settingsLede }}
      </p>
      @if (error()) {
        <p class="error">
          {{ error() }}
          <button type="button" class="linkish" (click)="error.set(null)">
            Dismiss
          </button>
        </p>
      }
      <section class="surface-card pad">
        <h2>Profile</h2>
        @if (loading()) {
          <kb-status kind="loading" title="Loading your profile" />
        } @else {
          <p class="page-lede">
            The identity credited on articles you review &amp; approve — shown
            to readers only with your consent below.
          </p>
          <form
            (submit)="saveProfile($event)"
            [attr.aria-busy]="busy() !== null"
          >
            <div class="photo-row">
              <kb-avatar
                [photoUrl]="profile()?.photoUrl"
                [name]="profile()?.displayName ?? session.displayName()"
              />
              <div>
                <label
                  class="quiet"
                  style="display: inline-block; cursor: pointer"
                >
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
            <div class="field-grid" style="margin-top: 20px">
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
                name="bio"
                rows="3"
                placeholder="A sentence or two readers will see on your byline"
                >{{ profile()?.bio ?? "" }}</textarea>
              <span class="page-lede"
                >Do not enter PHI or patient information.</span
              >
            </label>
            <label class="consent">
              <input
                type="checkbox"
                name="displayConsent"
                [checked]="profile()?.displayConsent === true"
              />
              <span>
                <strong>
                  Show my name and photo on articles I review &amp; approve
                </strong>
                <span class="page-lede">
                  When off, your identity is never shown on a byline.
                </span>
              </span>
            </label>
            <div class="form-foot">
              @if (savedAt()) {
                <span class="page-lede"
                  >Saved {{ relativeWhen(savedAt()) }}</span
                >
              }
              <button
                type="submit"
                class="primary"
                [disabled]="busy() !== null"
              >
                {{ busy() === "save" ? "Saving…" : "Save profile" }}
              </button>
            </div>
          </form>
        }
      </section>
      <section class="surface-card pad" style="margin-top: 16px">
        <h2>Appearance</h2>
        <p class="page-lede">
          Theme for this device. Printing always uses the light palette. The
          navy banner stays navy in both themes.
        </p>
        <div class="segmented" style="margin-top: 14px">
          <button
            type="button"
            [class.active]="tenant.mode() === 'light'"
            (click)="tenant.choose('light')"
          >
            ☀ Light
          </button>
          <button
            type="button"
            [class.active]="tenant.mode() === 'dark'"
            (click)="tenant.choose('dark')"
          >
            ☾ Dark
          </button>
        </div>
      </section>
      <section id="inbox" class="surface-card pad" style="margin-top: 16px">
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
            <article class="list-row" style="padding-left: 0; padding-right: 0">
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
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly uploads = new RequestScope(inject(DestroyRef));
  readonly profile = signal<Profile | null>(null);
  readonly error = signal<string | null>(null);
  readonly savedAt = signal<string | null>(null);
  readonly loading = signal(true);
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  private readonly uid = computed(() => this.session.identity()?.uid ?? null);

  constructor() {
    effect(() => {
      const uid = this.uid();
      untracked(() => {
        if (uid) {
          void this.loadProfile();
        } else {
          this.profile.set(null);
          this.loading.set(false);
        }
      });
    });
  }

  inboxRoute(href: string | null | undefined): string | null {
    return href?.startsWith("/") && !href.startsWith("//") ? href : null;
  }

  async saveProfile(event: Event): Promise<void> {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
    await runExclusive(this.busy, "save", async () => {
      try {
        this.profile.set(
          await this.api.put<Profile>("/api/me/profile", {
            displayName: String(form.get("displayName") ?? ""),
            title: String(form.get("title") ?? "") || null,
            credentials: String(form.get("credentials") ?? "") || null,
            bio: String(form.get("bio") ?? "") || null,
            displayConsent: form.get("displayConsent") === "on",
          }),
        );
        this.savedAt.set(new Date().toISOString());
        this.toasts.success("Profile saved.");
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      await this.session.refresh();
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
    const body = new FormData();
    body.append("photo", file);
    const signal = this.uploads.signal();
    await runExclusive(this.busy, "photo", async () => {
      try {
        this.profile.set(
          await this.api.post<Profile>("/api/me/profile/photo", body, {
            signal,
          }),
        );
        this.savedAt.set(new Date().toISOString());
        this.toasts.success("Photo updated.");
      } catch (cause) {
        if (isCancelled(cause)) {
          return;
        }
        toastFailure(this.toasts, cause);
      }
    });
  }

  private async loadProfile(): Promise<void> {
    this.loading.set(true);
    try {
      this.profile.set(await this.api.get<Profile>("/api/me/profile"));
    } catch (cause) {
      this.error.set(describeError(cause));
    } finally {
      this.loading.set(false);
    }
  }
}
