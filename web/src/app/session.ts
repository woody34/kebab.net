import {
  Injectable,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService } from "./api";

export interface SessionIdentity {
  uid: string;
  name?: string | null;
  roles: string[];
}

const TOKEN_KEY = "kebab-token";

@Injectable({ providedIn: "root" })
export class SessionStore {
  private readonly api = inject(ApiService);

  /** Bearer token for the current session; null means signed out. */
  readonly token = signal<string | null>(localStorage.getItem(TOKEN_KEY));
  readonly identity = signal<SessionIdentity | null>(null);
  /** True once /api/me has been consulted (or skipped for lack of a token). */
  readonly checked = signal(false);

  readonly signedOut = computed(
    () => this.checked() && this.identity() === null,
  );
  readonly displayName = computed(
    () => this.identity()?.name ?? this.identity()?.uid ?? "Reader",
  );
  readonly role = computed(() => this.identity()?.roles[0] ?? "Reader");
  readonly mayReview = computed(
    () =>
      this.identity()?.roles.includes("Reviewer") === true || this.mayAdmin(),
  );
  readonly mayAdmin = computed(
    () => this.identity()?.roles.includes("Admin") === true,
  );

  constructor() {
    effect(() => {
      this.token();
      untracked(() => void this.refresh());
    });
  }

  use(token: string): void {
    const trimmed = token.trim();
    if (!trimmed) {
      return;
    }
    localStorage.setItem(TOKEN_KEY, trimmed);
    this.token.set(trimmed);
  }

  signOut(): void {
    localStorage.removeItem(TOKEN_KEY);
    this.token.set(null);
  }

  async refresh(): Promise<void> {
    if (!this.token()) {
      this.identity.set(null);
      this.checked.set(true);
      return;
    }
    try {
      this.identity.set(await this.api.get<SessionIdentity>("/api/me"));
    } catch {
      this.identity.set(null);
    } finally {
      this.checked.set(true);
    }
  }
}
