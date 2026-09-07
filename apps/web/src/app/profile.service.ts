import { Service, computed, inject } from "@angular/core";
import { ApiService, isCancelled, toastFailure } from "./api.service";
import { ToastStore } from "./shared/toast.service";
import { SessionStore } from "./session.service";
import { DataCache } from "./data-cache.service";
import { Profile } from "./models";
import {
  cachedResource,
  errorText,
  firstLoad,
  valueOr,
} from "./shared/cached-resource";

const PATH = "/api/me/profile";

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

  private readonly own = cachedResource<Profile | null>(
    this.cache,
    () => (this.session.identity() ? PATH : undefined),
    null,
  );

  readonly profile = valueOr(this.own, null);
  readonly loading = firstLoad(this.own);
  readonly error = errorText(this.own);

  readonly photoUrl = computed(() => this.profile()?.photoUrl ?? null);
  readonly displayName = computed(
    () => this.profile()?.displayName ?? this.session.displayName(),
  );

  set(profile: Profile): void {
    this.own.set(profile);
    this.cache.put(PATH, profile);
  }

  /** Save the editable fields; the session's display name follows. */
  async save(changes: Omit<Profile, "photoUrl">): Promise<boolean> {
    try {
      this.set(await this.api.put<Profile>(PATH, changes));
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
      this.set(await this.api.post<Profile>(`${PATH}/photo`, body, { signal }));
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
}
