import { Component, computed, inject, input, signal } from "@angular/core";
import { httpResource } from "@angular/common/http";
import {
  FormField,
  disabled,
  email as emailRule,
  form,
  maxLength,
  required,
  submit as submitForm,
} from "@angular/forms/signals";
import { Router } from "@angular/router";
import { ViewTransitions } from "../shared/view-transitions.service";
import { inAppPath } from "./return-path";
import { DemoAccount } from "../models";
import { SessionStore } from "../session.service";
import { TenantStore } from "../tenant.service";
import { AvatarComponent } from "../shared/avatar.component";

@Component({
  selector: "kb-login",
  imports: [AvatarComponent, FormField],
  template: `
    <main id="kb-main" class="login-shell">
      <div class="login-intro">
        <div class="login-brand">
          @if (tenant.copy().logoUrl) {
            <img
              [src]="tenant.copy().logoUrl"
              [alt]="tenant.copy().companyName"
            />
          } @else {
            <span class="brand-mark" aria-hidden="true"></span>
          }
          <span>{{ eyebrow() }}</span>
        </div>
        <h1>Verified answers,<br />one search away.</h1>
        <p>
          There is no public knowledge base. Sign in with the email and password
          for your kebab account.
        </p>
      </div>
      <form
        class="login-card glass"
        [class.enter]="enter"
        [class.is-waiting]="session.signingIn()"
        (submit)="submit($event)"
        [attr.aria-busy]="session.loading() || session.signingIn()"
      >
        <h2>Sign in</h2>
        @if (plugin(); as id) {
          <p class="auth-plugin">
            Signing in through the <code>{{ id }}</code> auth sidecar.
          </p>
        } @else {
          <p class="auth-plugin">
            Use the email and password for your account.
          </p>
        }
        <label class="field">
          <span>Email</span>
          <input
            type="email"
            autocomplete="username"
            placeholder="you@kebab.local"
            [formField]="credentials.email"
          />
        </label>
        <label class="field">
          <span>Password</span>
          <input
            type="password"
            autocomplete="current-password"
            placeholder="••••••••"
            [formField]="credentials.password"
          />
        </label>
        @if (session.error(); as message) {
          <p class="error" role="alert">{{ message }}</p>
        }
        <button type="submit" class="primary" [disabled]="session.loading()">
          {{ session.loading() ? "Signing in…" : "Sign in" }}
        </button>
        @if (demo().length) {
          <div class="demo-divider">Development accounts</div>
          <div class="demo-list">
            @for (account of demo(); track account.email) {
              <button
                type="button"
                class="demo-row"
                [disabled]="session.loading()"
                (click)="signInAs(account)"
              >
                <kb-avatar [name]="account.name" />
                <span class="acct-id">
                  <strong>{{ account.name }}</strong>
                  <span>{{ account.email }}</span>
                </span>
                <span class="chip role plain acct-role">
                  {{ account.roles.join(", ") }}
                </span>
              </button>
            }
          </div>
        }
      </form>
    </main>
  `,
})
export class LoginPage {
  readonly session = inject(SessionStore);
  readonly tenant = inject(TenantStore);
  private readonly router = inject(Router);
  /**
   * Slide the card in from the right on a cold load. When the page arrives
   * through a router view transition the transition does that instead, so
   * the in-page animation stays off to avoid doubling the motion.
   */
  readonly enter = !inject(ViewTransitions).active();
  /** Where to go after signing in (`?next=`), bound from the route. */
  readonly next = input<string>();
  /**
   * What is typed into the two fields. A schema rather than the browser's own
   * `required`, because the same rules then hold for the demo buttons, which
   * fill the fields rather than submitting the form.
   */
  readonly signIn = signal({ email: "", password: "" });
  readonly credentials = form(this.signIn, (path) => {
    // Both fields go read-only while a sign-in is in flight. Expressed in the
    // schema because the directive owns the control's disabled state, and the
    // compiler refuses a [disabled] binding beside it.
    disabled(path, { when: () => this.session.loading() });
    required(path.email, { message: "Enter your email" });
    emailRule(path.email, { message: "That does not look like an email" });
    maxLength(path.email, 320);
    required(path.password, { message: "Enter your password" });
    maxLength(path.password, 200);
  });
  /**
   * Which auth sidecar is in play, and the seeded accounts a developer can
   * sign in as. Both are public reads with nothing to invalidate them, and
   * either may legitimately answer with nothing, so they go straight to
   * `httpResource` rather than through a cache scope.
   */
  private readonly authPlugin = httpResource<{ id: string }>(
    () => "/api/auth/plugin",
  );
  private readonly demoAccounts = httpResource<DemoAccount[]>(
    () => "/api/auth/demo",
    { defaultValue: NO_ACCOUNTS },
  );
  readonly plugin = computed(() =>
    this.authPlugin.hasValue() ? this.authPlugin.value().id : null,
  );
  readonly demo = computed(() =>
    this.demoAccounts.hasValue() ? this.demoAccounts.value() : NO_ACCOUNTS,
  );

  eyebrow(): string {
    const copy = this.tenant.copy();
    return copy.companyName === copy.appTitle
      ? copy.appTitle
      : `${copy.companyName} · ${copy.appTitle}`;
  }

  async signInAs(account: DemoAccount): Promise<void> {
    this.signIn.set({ email: account.email, password: account.password });
    await this.completeSignIn(account.email, account.password);
  }

  async submit(event: Event): Promise<void> {
    event.preventDefault();
    await submitForm(this.credentials, async (entered) => {
      const { email, password } = entered().value();
      await this.completeSignIn(email.trim(), password);
    });
  }

  private async completeSignIn(email: string, password: string): Promise<void> {
    this.session.signInName.set(email);
    this.session.signInStage.set("Checking your credentials…");
    this.session.signingIn.set(true);
    try {
      await this.session.signIn(email, password);
    } catch {
      this.session.signingIn.set(false);
      return;
    }
    this.session.signInStage.set("Loading your workspace…");
    // The shell clears signingIn once a page other than login has rendered.
    await this.router.navigateByUrl(inAppPath(this.next() ?? null));
  }
}

const NO_ACCOUNTS: DemoAccount[] = [];
