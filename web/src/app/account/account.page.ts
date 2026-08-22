import {
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiService, describeError } from "../api";
import { safeUrl } from "../markdown/safe-markdown";
import { AvatarComponent } from "../shared/avatar.component";
import { AdminTriageComponent } from "./admin-triage.component";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

interface InboxItem {
  id: string;
  title: string;
  body: string;
  href?: string | null;
  readAt?: string | null;
}

interface Profile {
  displayName: string;
  title?: string | null;
  credentials?: string | null;
  bio?: string | null;
  photoUrl?: string | null;
  displayConsent: boolean;
}

@Component({
  selector: "kb-account",
  imports: [RouterLink, AvatarComponent, AdminTriageComponent],
  template: `
    <section class="page">
      <h1>Account</h1>
      @if (session.identity()) {
        <p class="lede">{{ session.displayName() }} · {{ session.role() }}</p>
      }

      @if (error()) {
        <p class="error">
          {{ error() }}
          <button type="button" class="ghost" (click)="error.set(null)">
            Dismiss
          </button>
        </p>
      }

      <section class="card">
        <h2>Session</h2>
        @if (session.identity(); as identity) {
          <p class="lede">
            Signed in as {{ session.displayName() }} ·
            {{ identity.roles.join(", ") }}
          </p>
          <button type="button" class="ghost" (click)="session.signOut()">
            Sign out
          </button>
        } @else {
          <p class="lede">Signed out. Paste a session token to sign in.</p>
        }
        <form (submit)="useToken($event)">
          <label>Session token <input name="token" /></label>
          <button type="submit">Use token</button>
        </form>
      </section>

      <section class="card">
        <h2>Theme</h2>
        <div class="row">
          <button type="button" (click)="tenant.choose('system')">
            System
          </button>
          <button type="button" class="ghost" (click)="tenant.choose('light')">
            Light
          </button>
          <button type="button" class="ghost" (click)="tenant.choose('dark')">
            Dark
          </button>
        </div>
      </section>

      @if (session.identity()) {
        <section class="card">
          <h2>Profile</h2>
          <form (submit)="saveProfile($event)">
            <label
              >Display name
              <input
                name="displayName"
                [value]="profile()?.displayName ?? session.displayName()"
            /></label>
            <label
              >Title <input name="title" [value]="profile()?.title ?? ''"
            /></label>
            <label
              >Credentials
              <input name="credentials" [value]="profile()?.credentials ?? ''"
            /></label>
            <label
              >Bio <textarea name="bio">{{ profile()?.bio ?? "" }}</textarea>
            </label>
            <label>
              Photo
              <input
                type="file"
                accept="image/png,image/jpeg,image/webp"
                (change)="uploadPhoto($event)"
              />
            </label>
            @if (profile()?.photoUrl) {
              <p class="lede">
                <kb-avatar [photoUrl]="profile()!.photoUrl" />
                Current photo
              </p>
            }
            <label>
              <input
                type="checkbox"
                name="displayConsent"
                [checked]="profile()?.displayConsent === true"
              />
              Show my identity on bylines
            </label>
            <button type="submit">Save</button>
          </form>
        </section>

        <section class="card">
          <h2>Inbox</h2>
          @for (item of inbox(); track item.id) {
            <article class="row">
              <div>
                <strong>
                  @if (inboxRoute(item); as link) {
                    <a [routerLink]="link">{{ item.title }}</a>
                  } @else {
                    @if (inboxHref(item); as link) {
                      <a [href]="link">{{ item.title }}</a>
                    } @else {
                      {{ item.title }}
                    }
                  }
                </strong>
                <p>{{ item.body }}</p>
              </div>
              @if (!item.readAt) {
                <button type="button" class="ghost" (click)="markRead(item.id)">
                  Mark read
                </button>
              }
            </article>
          }
        </section>
      } @else if (session.checked()) {
        <p class="lede">
          Paste a session token above to manage your profile and inbox.
        </p>
      }

      @if (session.mayAdmin()) {
        <kb-admin-triage (errored)="error.set($event)" />
      }
    </section>
  `,
})
export class AccountPage {
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  private readonly api = inject(ApiService);
  readonly profile = signal<Profile | null>(null);
  readonly inbox = signal<InboxItem[]>([]);
  readonly error = signal<string | null>(null);

  private readonly uid = computed(() => this.session.identity()?.uid ?? null);

  constructor() {
    effect(() => {
      const uid = this.uid();
      untracked(() => {
        if (uid) {
          void this.loadPersonal();
        } else {
          this.profile.set(null);
          this.inbox.set([]);
        }
      });
    });
  }

  useToken(event: Event): void {
    event.preventDefault();
    const form = event.target as HTMLFormElement;
    const token = String(new FormData(form).get("token") ?? "").trim();
    if (!token) return;
    this.session.use(token);
    form.reset();
  }

  inboxRoute(item: InboxItem): string | null {
    return item.href?.startsWith("/") && !item.href.startsWith("//")
      ? item.href
      : null;
  }

  inboxHref(item: InboxItem): string | null {
    if (!item.href || item.href.startsWith("/")) return null;
    return safeUrl(item.href);
  }

  async saveProfile(event: Event): Promise<void> {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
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
    } catch (cause) {
      this.error.set(describeError(cause));
      return;
    }
    await this.session.refresh();
  }

  async uploadPhoto(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const body = new FormData();
    body.append("photo", file);
    try {
      this.profile.set(
        await this.api.post<Profile>("/api/me/profile/photo", body),
      );
    } catch (cause) {
      this.error.set(describeError(cause));
    }
  }

  async markRead(id: string): Promise<void> {
    try {
      const updated = await this.api.post<InboxItem>(
        `/api/me/inbox/${id}/read`,
      );
      this.inbox.update((items) =>
        items.map((item) => (item.id === id ? updated : item)),
      );
    } catch (cause) {
      this.error.set(describeError(cause));
    }
  }

  private async loadPersonal(): Promise<void> {
    try {
      this.profile.set(await this.api.get<Profile>("/api/me/profile"));
      this.inbox.set(await this.api.get<InboxItem[]>("/api/me/inbox"));
    } catch (cause) {
      this.error.set(describeError(cause));
    }
  }
}
