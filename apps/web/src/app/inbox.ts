import {
  Injectable,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, describeError, toastFailure } from "./api";
import { InboxItem } from "./models";
import { SessionStore } from "./session";
import { ToastStore } from "./shared/toast";
import { DataCache } from "./data-cache";

@Injectable({ providedIn: "root" })
export class InboxStore {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly toasts = inject(ToastStore);
  private readonly cache = inject(DataCache).scope("inbox");

  readonly items = signal<InboxItem[]>([]);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);
  private generation = 0;
  readonly unread = computed(
    () => this.items().filter((item) => !item.readAt).length,
  );

  constructor() {
    effect(() => {
      const uid = this.session.identity()?.uid ?? null;
      untracked(() => void this.load(uid));
    });
  }

  async markRead(id: string): Promise<void> {
    try {
      const updated = await this.api.post<InboxItem>(
        `/api/me/inbox/${encodeURIComponent(id)}/read`,
      );
      this.items.update((items) =>
        items.map((item) => (item.id === id ? updated : item)),
      );
      this.cache.put("/api/me/inbox", this.items());
    } catch (cause) {
      toastFailure(this.toasts, cause);
    }
  }

  async markAllRead(): Promise<void> {
    try {
      await this.api.post("/api/me/inbox/read-all");
      const now = new Date().toISOString();
      this.items.update((items) =>
        items.map((item) => (item.readAt ? item : { ...item, readAt: now })),
      );
      this.cache.put("/api/me/inbox", this.items());
    } catch (cause) {
      toastFailure(this.toasts, cause);
    }
  }

  private async load(uid: string | null): Promise<void> {
    const gen = ++this.generation;
    if (!uid) {
      this.items.set([]);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    this.loading.set(true);
    try {
      const items = await this.cache.get<InboxItem[]>("/api/me/inbox");
      if (gen !== this.generation) {
        return;
      }
      this.items.set(items);
      this.error.set(null);
    } catch (cause) {
      if (gen !== this.generation) {
        return;
      }
      this.items.set([]);
      this.error.set(describeError(cause));
    } finally {
      if (gen === this.generation) {
        this.loading.set(false);
      }
    }
  }
}
