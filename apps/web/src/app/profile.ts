import {
  Injectable,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, describeError } from "./api";
import { SessionStore } from "./session";
import { DataCache } from "./data-cache";

export interface Profile {
  displayName: string;
  title?: string | null;
  credentials?: string | null;
  bio?: string | null;
  photoUrl?: string | null;
  displayConsent: boolean;
}

/**
 * The signed-in user's own profile, shared by the toolbar avatar, the account
 * menu, and Settings. Loaded once per session; Settings writes back here after
 * a save or photo upload so the avatar in the toolbar updates immediately.
 */
@Injectable({ providedIn: "root" })
export class ProfileStore {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly cache = inject(DataCache).scope("profile");
  private generation = 0;

  readonly profile = signal<Profile | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);

  readonly photoUrl = computed(() => this.profile()?.photoUrl ?? null);
  readonly displayName = computed(
    () => this.profile()?.displayName ?? this.session.displayName(),
  );

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      untracked(() => void this.load(uid));
    });
  }

  set(profile: Profile): void {
    this.profile.set(profile);
    this.cache.put("/api/me/profile", profile);
  }

  private async load(uid: string | null): Promise<void> {
    const gen = ++this.generation;
    if (!uid) {
      this.profile.set(null);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    this.loading.set(true);
    this.error.set(null);
    try {
      const profile = await this.cache.get<Profile>("/api/me/profile");
      if (gen === this.generation) {
        this.profile.set(profile);
      }
    } catch (cause) {
      if (gen === this.generation) {
        this.error.set(describeError(cause));
      }
    } finally {
      if (gen === this.generation) {
        this.loading.set(false);
      }
    }
  }
}
