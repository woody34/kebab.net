import { Injectable, computed, inject, signal } from "@angular/core";
import { ApiError, ApiService } from "./api";
import { SessionIdentity } from "./models";

@Injectable({ providedIn: "root" })
export class SessionStore {
  private readonly api = inject(ApiService);
  private generation = 0;
  private inflight: Promise<void> | null = null;

  /**
   * Optional bearer for machine-style callers. Browser sessions use the
   * HttpOnly cookie issued by POST /api/auth/login — this stays null.
   */
  readonly token = signal<string | null>(null);
  readonly identity = signal<SessionIdentity | null>(null);
  readonly checked = signal(false);
  readonly loading = signal(false);
  /**
   * A sign-in is under way: from the click until the destination page has
   * rendered. Lives here rather than on the login page because the shell
   * swaps outlets when the identity arrives, recreating that page.
   */
  readonly signingIn = signal(false);
  readonly signInStage = signal("");
  readonly signInName = signal("");
  readonly error = signal<string | null>(null);

  readonly signedOut = computed(
    () => this.checked() && this.identity() === null,
  );
  readonly displayName = computed(
    () => this.identity()?.name ?? this.identity()?.uid ?? "Reader",
  );
  readonly email = computed(() => this.identity()?.email ?? null);
  readonly role = computed(() => this.identity()?.roles[0] ?? "Reader");
  readonly mayControl = computed(
    () => this.identity()?.roles.includes("Root") === true,
  );
  readonly mayAdmin = computed(
    () =>
      this.identity()?.roles.includes("Admin") === true || this.mayControl(),
  );
  readonly mayReview = computed(
    () =>
      this.identity()?.roles.includes("Reviewer") === true || this.mayAdmin(),
  );

  ensure(): Promise<void> {
    if (this.checked()) {
      return Promise.resolve();
    }
    if (this.inflight) {
      return this.inflight;
    }
    this.inflight = this.refresh().finally(() => {
      this.inflight = null;
    });
    return this.inflight;
  }

  async signIn(email: string, password: string): Promise<SessionIdentity> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const identity = await this.api.post<SessionIdentity>("/api/auth/login", {
        email,
        password,
      });
      this.generation += 1;
      this.token.set(null);
      this.identity.set(identity);
      this.checked.set(true);
      return identity;
    } catch (cause) {
      const message =
        cause instanceof ApiError && cause.status === 401
          ? "Email or password is incorrect."
          : cause instanceof ApiError
            ? cause.message
            : "Could not sign in. Try again.";
      this.error.set(message);
      throw new Error(message);
    } finally {
      this.loading.set(false);
    }
  }

  async signOut(): Promise<void> {
    this.generation += 1;
    try {
      await this.api.post("/api/auth/logout");
    } catch {
      /* still clear locally */
    }
    this.token.set(null);
    this.identity.set(null);
    this.checked.set(true);
    this.error.set(null);
  }

  async refresh(): Promise<void> {
    const gen = ++this.generation;
    this.loading.set(true);
    try {
      // /api/me answers 200 with a null body for a signed-out caller, so an
      // ordinary guest arriving at the login page is not an exception.
      const identity = await this.api.get<SessionIdentity | null>("/api/me");
      if (gen === this.generation) {
        this.identity.set(identity);
      }
    } catch {
      if (gen === this.generation) {
        this.identity.set(null);
      }
    } finally {
      if (gen === this.generation) {
        this.checked.set(true);
        this.loading.set(false);
      }
    }
  }
}
