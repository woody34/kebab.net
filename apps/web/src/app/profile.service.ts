import {
  Service,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import {
  ApiService,
  describeError,
  isCancelled,
  toastFailure,
} from "./api.service";
import { ToastStore } from "./shared/toast.service";
import { SessionStore } from "./session.service";
import { DataCache } from "./data-cache.service";
import { Profile } from "./models";
import { Latest } from "./shared/latest";

/**
 * The signed-in user's own profile, shared by the toolbar avatar, the account
 * menu, and Settings. Loaded once per session; Settings writes back here after
 * a save or photo upload so the avatar in the toolbar updates immediately.
 */
@Service()
export class ProfileStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly session = inject(SessionStore);
  private readonly cache = inject(DataCache).scope("profile");
  private readonly latest = new Latest();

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

  /** Save the editable fields; the session's display name follows. */
  async save(changes: Omit<Profile, "photoUrl">): Promise<boolean> {
    try {
      this.set(await this.api.put<Profile>("/api/me/profile", changes));
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    this.toasts.success("Profile saved.");
    await this.session.refresh();
    return true;
  }

  /** Resolves to null when a newer upload cancelled this one. */
  async uploadPhoto(file: File, signal: AbortSignal): Promise<boolean | null> {
    const body = new FormData();
    body.append("photo", file);
    try {
      this.set(
        await this.api.post<Profile>("/api/me/profile/photo", body, {
          signal,
        }),
      );
    } catch (cause) {
      if (isCancelled(cause)) {
        return null;
      }
      toastFailure(this.toasts, cause);
      return false;
    }
    this.toasts.success("Photo updated.");
    return true;
  }

  private async load(uid: string | null): Promise<void> {
    const current = this.latest.begin();
    if (!uid) {
      this.profile.set(null);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    this.error.set(null);
    const { error } = await this.cache.load<Profile>(
      "/api/me/profile",
      (profile) => this.profile.set(profile),
      { loading: this.loading, current },
    );
    if (error) {
      this.error.set(describeError(error));
    }
  }
}
