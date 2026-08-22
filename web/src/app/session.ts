import { Injectable, computed, signal } from "@angular/core";

export interface SessionIdentity {
  uid: string;
  name?: string | null;
  roles: string[];
}

@Injectable({ providedIn: "root" })
export class SessionStore {
  readonly token = signal(localStorage.getItem("kebab-token") ?? "dev-reader");
  readonly identity = signal<SessionIdentity | null>(null);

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
    void this.refresh();
  }

  use(token: string): void {
    this.token.set(token);
    localStorage.setItem("kebab-token", token);
    void this.refresh();
  }

  headers(): Record<string, string> {
    return {
      ...this.authorizationHeader(),
      "Content-Type": "application/json",
    };
  }

  authorizationHeader(): Record<string, string> {
    return { Authorization: `Bearer ${this.token()}` };
  }

  async refresh(): Promise<void> {
    const response = await fetch("/api/me", { headers: this.headers() });
    if (!response.ok) {
      this.identity.set(null);
      return;
    }
    this.identity.set(await response.json());
  }
}
