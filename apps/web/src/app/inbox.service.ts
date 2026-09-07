import { Service, computed, inject } from "@angular/core";
import { ApiService, toastFailure } from "./api.service";
import { InboxItem } from "./models";
import { SessionStore } from "./session.service";
import { ToastStore } from "./shared/toast.service";
import { DataCache } from "./data-cache.service";
import {
  cachedResource,
  errorText,
  firstLoad,
  valueOr,
} from "./shared/cached-resource";

const PATH = "/api/me/inbox";
const EMPTY: InboxItem[] = [];

@Service()
export class InboxStore {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly toasts = inject(ToastStore);
  private readonly cache = inject(DataCache).scope("inbox");

  private readonly notifications = cachedResource<InboxItem[]>(
    this.cache,
    () => (this.session.identity() ? PATH : undefined),
    EMPTY,
  );

  readonly items = valueOr(this.notifications, EMPTY);
  readonly error = errorText(this.notifications);
  readonly loading = firstLoad(this.notifications);
  readonly unread = computed(
    () => this.items().filter((item) => !item.readAt).length,
  );

  async markRead(id: string): Promise<void> {
    try {
      const updated = await this.api.post<InboxItem>(
        `${PATH}/${encodeURIComponent(id)}/read`,
      );
      this.apply((items) =>
        items.map((item) => (item.id === id ? updated : item)),
      );
    } catch (cause) {
      toastFailure(this.toasts, cause);
    }
  }

  async markAllRead(): Promise<void> {
    try {
      await this.api.post(`${PATH}/read-all`);
      const now = new Date().toISOString();
      this.apply((items) =>
        items.map((item) => (item.readAt ? item : { ...item, readAt: now })),
      );
    } catch (cause) {
      toastFailure(this.toasts, cause);
    }
  }

  /**
   * Fold the server's answer into what is shown and into the cache, so
   * leaving the page and coming back does not resurrect the unread dot.
   */
  private apply(change: (items: InboxItem[]) => InboxItem[]): void {
    if (!this.notifications.hasValue()) {
      return;
    }
    const next = change(this.notifications.value());
    this.notifications.set(next);
    this.cache.put(PATH, next);
  }
}
