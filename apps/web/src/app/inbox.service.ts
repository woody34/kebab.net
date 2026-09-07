import {
  Service,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from "@angular/core";
import { ApiService, describeError, toastFailure } from "./api.service";
import { InboxItem } from "./models";
import { SessionStore } from "./session.service";
import { ToastStore } from "./shared/toast.service";
import { DataCache } from "./data-cache.service";
import { Latest } from "./shared/latest";

@Service()
export class InboxStore {
  private readonly api = inject(ApiService);
  private readonly session = inject(SessionStore);
  private readonly toasts = inject(ToastStore);
  private readonly cache = inject(DataCache).scope("inbox");

  readonly items = signal<InboxItem[]>([]);
  readonly error = signal<string | null>(null);
  readonly loading = signal(false);
  private readonly latest = new Latest();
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
    const current = this.latest.begin();
    if (!uid) {
      this.items.set([]);
      this.error.set(null);
      this.loading.set(false);
      return;
    }
    const { error } = await this.cache.load<InboxItem[]>(
      "/api/me/inbox",
      (items) => {
        this.items.set(items);
        this.error.set(null);
      },
      { loading: this.loading, current },
    );
    if (error) {
      this.items.set([]);
      this.error.set(describeError(error));
    }
  }
}
