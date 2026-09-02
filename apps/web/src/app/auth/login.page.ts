import { Component, inject, signal } from "@angular/core";
import { ActivatedRoute, Router } from "@angular/router";
import { ApiError, ApiService } from "../api";
import { inAppPath } from "./return-path";
import { DemoAccount } from "../models";
import { SessionStore } from "../session";
import { TenantStore } from "../tenant";

@Component({
  selector: "kb-login",
  template: `
    <div class="login-shell">
      <div class="login-hero">
        <div class="banner-dots" aria-hidden="true"></div>
        <div class="banner-inner">
          <p class="wordmark">
            @if (tenant.copy().logoUrl) {
              <img
                [src]="tenant.copy().logoUrl"
                [alt]="tenant.copy().companyName"
              />
            } @else {
              {{ tenant.copy().logoText }}
            }
          </p>
          <h1>{{ tenant.copy().appTitle }}</h1>
        </div>
      </div>
      <form
        class="login-card"
        (submit)="submit($event)"
        [attr.aria-busy]="session.loading()"
      >
        <h1>Sign in</h1>
        <p class="page-lede">
          There is no public knowledge base. Use the email and password for your
          kebab account.
        </p>
        @if (plugin(); as id) {
          <p class="auth-plugin">
            Signing in through the <code>{{ id }}</code> auth sidecar.
          </p>
        }
        @if (session.error(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }
        <label class="field">
          <span>Email</span>
          <input
            type="email"
            name="email"
            autocomplete="username"
            required
            [disabled]="session.loading()"
            [value]="email()"
            (input)="onEmail($event)"
          />
        </label>
        <label class="field">
          <span>Password</span>
          <input
            type="password"
            name="password"
            autocomplete="current-password"
            required
            [disabled]="session.loading()"
            [value]="password()"
            (input)="onPassword($event)"
          />
        </label>
        <button type="submit" class="primary" [disabled]="session.loading()">
          {{ session.loading() ? "Signing in…" : "Sign in" }}
        </button>
        @if (demo().length) {
          <div class="demo-list">
            <p>Development accounts — click one to sign in</p>
            @for (account of demo(); track account.email) {
              <button
                type="button"
                [disabled]="session.loading()"
                (click)="signInAs(account)"
              >
                {{ account.name }} · {{ account.email }} ({{
                  account.roles.join(", ")
                }})
              </button>
            }
          </div>
        }
      </form>
    </div>
  `,
})
export class LoginPage {
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  readonly email = signal("");
  readonly password = signal("");
  readonly demo = signal<DemoAccount[]>([]);
  readonly plugin = signal<string | null>(null);

  constructor() {
    void this.loadPlugin();
    void this.loadDemo();
  }

  onEmail(event: Event): void {
    this.email.set((event.target as HTMLInputElement).value);
  }

  onPassword(event: Event): void {
    this.password.set((event.target as HTMLInputElement).value);
  }

  async signInAs(account: DemoAccount): Promise<void> {
    this.email.set(account.email);
    this.password.set(account.password);
    await this.completeSignIn(account.email, account.password);
  }

  async submit(event: Event): Promise<void> {
    event.preventDefault();
    await this.completeSignIn(this.email().trim(), this.password());
  }

  private async completeSignIn(email: string, password: string): Promise<void> {
    try {
      await this.session.signIn(email, password);
    } catch {
      return;
    }
    const next = this.route.snapshot.queryParamMap.get("next");
    await this.router.navigateByUrl(inAppPath(next));
  }

  private async loadPlugin(): Promise<void> {
    try {
      const loaded = await this.api.get<{ id: string }>("/api/auth/plugin");
      this.plugin.set(loaded.id);
    } catch {
      this.plugin.set(null);
    }
  }

  private async loadDemo(): Promise<void> {
    try {
      this.demo.set(await this.api.get<DemoAccount[]>("/api/auth/demo"));
    } catch (cause) {
      if (cause instanceof ApiError && cause.status === 404) {
        this.demo.set([]);
        return;
      }
      this.demo.set([]);
    }
  }
}
