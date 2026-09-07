import { Service, computed, inject } from "@angular/core";
import { ApiService, isCancelled, toastFailure } from "../api.service";
import { DataCache } from "../data-cache.service";
import {
  AppearanceEditor,
  AppearanceOverlay,
  TenantStore,
} from "../tenant.service";
import { ToastStore } from "../shared/toast.service";
import {
  cachedResource,
  errorText,
  firstLoad,
  valueOr,
} from "../shared/cached-resource";
import { changedFields } from "../shared/changed-fields";

const PATH = "/api/control/appearance";
const NO_OVERLAY: AppearanceOverlay = {};

/**
 * The tenant's appearance overlay as the Control page edits it. A save or
 * logo upload seeds the resource and the cache with the server's answer and
 * reloads the live tenant config so the toolbar changes at once.
 */
@Service()
export class AppearanceStore {
  private readonly api = inject(ApiService);
  private readonly toasts = inject(ToastStore);
  private readonly tenant = inject(TenantStore);
  private readonly cache = inject(DataCache).scope("control");

  private readonly editor = cachedResource<AppearanceEditor | null>(
    this.cache,
    () => PATH,
    null,
  );
  private readonly stored = valueOr(this.editor, null);

  readonly overlay = computed(() => this.stored()?.overlay ?? NO_OVERLAY);
  readonly error = errorText(this.editor);
  readonly loading = firstLoad(this.editor);

  /**
   * Send only the keys this operator changed. The logo key is left out
   * whatever it says here: it names an uploaded object, and the upload route
   * is the only thing allowed to move it.
   */
  async save(overlay: AppearanceOverlay): Promise<boolean> {
    const { logoObjectKey: _logo, ...edited } = overlay;
    try {
      this.apply(
        await this.api.patch<AppearanceEditor>(
          PATH,
          changedFields(this.overlay(), edited),
        ),
      );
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
    this.editor.set(editor);
    this.cache.put(PATH, editor);
  }
}
