import { Service, inject, signal } from "@angular/core";
import {
  ApiService,
  describeError,
  isCancelled,
  toastFailure,
} from "../api.service";
import { DataCache } from "../data-cache.service";
import {
  AppearanceEditor,
  AppearanceOverlay,
  TenantStore,
} from "../tenant.service";
import { ToastStore } from "../shared/toast.service";

const PATH = "/api/control/appearance";

/**
 * The tenant's appearance overlay as the Control page edits it. A save or
 * logo upload seeds the cache with the server's answer and reloads the
 * live tenant config so the toolbar changes at once.
 */
@Service()
export class AppearanceStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly tenant = inject(TenantStore);
  private readonly cache = inject(DataCache).scope("control");

  readonly overlay = signal<AppearanceOverlay>({});
  readonly error = signal<string | null>(null);
  readonly loading = signal(true);

  async load(): Promise<void> {
    const { error } = await this.cache.load<AppearanceEditor>(
      PATH,
      (editor) => this.overlay.set(editor.overlay ?? {}),
      { loading: this.loading },
    );
    if (error) {
      this.error.set(describeError(error));
    }
  }

  async save(overlay: AppearanceOverlay): Promise<boolean> {
    try {
      this.apply(await this.api.put<AppearanceEditor>(PATH, overlay));
    } catch (cause) {
      toastFailure(this.toasts, cause);
      return false;
    }
    await this.tenant.reload();
    this.toasts.success("Appearance saved.");
    return true;
  }

  /** Resolves to null when the upload was cancelled by a newer one. */
  async uploadLogo(file: File, signal: AbortSignal): Promise<boolean | null> {
    const body = new FormData();
    body.append("logo", file);
    try {
      this.apply(
        await this.api.post<AppearanceEditor>("/api/control/logo", body, {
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
    await this.tenant.reload();
    this.toasts.success("Logo updated.");
    return true;
  }

  private apply(editor: AppearanceEditor): void {
    this.overlay.set(editor.overlay);
    this.cache.put(PATH, editor);
  }
}
