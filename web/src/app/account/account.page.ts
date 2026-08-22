import { CommonModule } from "@angular/common";
import { Component, inject, signal } from "@angular/core";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

interface InboxItem {
  id: string;
  kind: string;
  title: string;
  body: string;
  href?: string | null;
  readAt?: string | null;
}

interface FeedbackItem {
  id: string;
  articleSlug: string;
  body: string;
  createdAt: string;
  redactedAt?: string | null;
  resolvedAt?: string | null;
}

interface ArticleRequest {
  id: string;
  title: string;
  reason: string;
  status: string;
  redactedAt?: string | null;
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
  standalone: true,
  imports: [CommonModule],
  template: `
    <section class="page">
      <h1>Account</h1>
      <p class="lede">{{ session.displayName() }} · {{ session.role() }}</p>

      <section class="card">
        <h2>Theme</h2>
        <div class="row">
          <button type="button" (click)="tenant.setTheme('system')">
            System
          </button>
          <button
            type="button"
            class="ghost"
            (click)="tenant.setTheme('light')"
          >
            Light
          </button>
          <button type="button" class="ghost" (click)="tenant.setTheme('dark')">
            Dark
          </button>
        </div>
      </section>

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
              <span
                class="avatar"
                [style.background-image]="'url(' + profile()!.photoUrl + ')'"
              ></span>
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
              <strong>{{ item.title }}</strong>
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

      @if (session.mayAdmin()) {
        <section class="card">
          <h2>Feedback triage</h2>
          @for (item of feedback(); track item.id) {
            <article class="row">
              <div>
                <strong>{{ item.articleSlug }}</strong>
                <p>{{ item.body }}</p>
              </div>
              @if (!item.redactedAt && !item.resolvedAt) {
                <button
                  type="button"
                  class="ghost"
                  (click)="resolveFeedback(item.id)"
                >
                  Resolve
                </button>
                <button type="button" class="ghost" (click)="redact(item.id)">
                  Redact
                </button>
              }
            </article>
          }
        </section>
        <section class="card">
          <h2>Article requests</h2>
          @for (item of requests(); track item.id) {
            <article class="row">
              <div>
                <strong>{{ item.title }}</strong>
                <p>{{ item.reason }} — {{ item.status }}</p>
              </div>
              @if (!item.redactedAt) {
                @if (item.status === "queued") {
                  <button
                    type="button"
                    class="ghost"
                    (click)="resolveRequest(item.id, 'in_progress')"
                  >
                    Start
                  </button>
                }
                @if (item.status !== "fulfilled") {
                  <button
                    type="button"
                    class="ghost"
                    (click)="resolveRequest(item.id, 'fulfilled')"
                  >
                    Fulfil
                  </button>
                }
                <button
                  type="button"
                  class="ghost"
                  (click)="redactRequest(item.id)"
                >
                  Redact
                </button>
              }
            </article>
          }
        </section>
      }
    </section>
  `,
})
export class AccountPage {
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  readonly profile = signal<Profile | null>(null);
  readonly inbox = signal<InboxItem[]>([]);
  readonly feedback = signal<FeedbackItem[]>([]);
  readonly requests = signal<ArticleRequest[]>([]);

  constructor() {
    void this.load();
  }

  async saveProfile(event: Event): Promise<void> {
    event.preventDefault();
    const form = new FormData(event.target as HTMLFormElement);
    await fetch("/api/me/profile", {
      method: "PUT",
      headers: this.session.headers(),
      body: JSON.stringify({
        displayName: String(form.get("displayName") ?? ""),
        title: String(form.get("title") ?? "") || null,
        credentials: String(form.get("credentials") ?? "") || null,
        bio: String(form.get("bio") ?? "") || null,
        displayConsent: form.get("displayConsent") === "on",
      }),
    });
    await this.session.refresh();
    await this.load();
  }

  async uploadPhoto(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const body = new FormData();
    body.append("photo", file);
    await fetch("/api/me/profile/photo", {
      method: "POST",
      headers: this.session.authorizationHeader(),
      body,
    });
    await this.load();
  }

  async markRead(id: string): Promise<void> {
    await fetch(`/api/me/inbox/${id}/read`, {
      method: "POST",
      headers: this.session.headers(),
    });
    await this.load();
  }

  async redact(id: string): Promise<void> {
    await fetch(`/api/admin/feedback/${id}/redact`, {
      method: "POST",
      headers: this.session.headers(),
    });
    await this.load();
  }

  async resolveFeedback(id: string): Promise<void> {
    await fetch(`/api/admin/feedback/${id}/resolve`, {
      method: "POST",
      headers: this.session.headers(),
    });
    await this.load();
  }

  async resolveRequest(
    id: string,
    status: "in_progress" | "fulfilled",
  ): Promise<void> {
    await fetch(`/api/admin/article-requests/${id}/resolve`, {
      method: "POST",
      headers: this.session.headers(),
      body: JSON.stringify({ status }),
    });
    await this.load();
  }

  async redactRequest(id: string): Promise<void> {
    await fetch(`/api/admin/article-requests/${id}/redact`, {
      method: "POST",
      headers: this.session.headers(),
    });
    await this.load();
  }

  private async load(): Promise<void> {
    const profile = await fetch("/api/me/profile", {
      headers: this.session.headers(),
    });
    if (profile.ok) this.profile.set(await profile.json());
    const inbox = await fetch("/api/me/inbox", {
      headers: this.session.headers(),
    });
    if (inbox.ok) this.inbox.set(await inbox.json());
    if (this.session.mayAdmin()) {
      const feedback = await fetch("/api/admin/feedback", {
        headers: this.session.headers(),
      });
      if (feedback.ok) this.feedback.set(await feedback.json());
      const requests = await fetch("/api/admin/article-requests", {
        headers: this.session.headers(),
      });
      if (requests.ok) this.requests.set(await requests.json());
    }
  }
}
