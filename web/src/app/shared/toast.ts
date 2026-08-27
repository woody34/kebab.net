import { Injectable, signal } from "@angular/core";

export type ToastKind = "success" | "error";

export interface Toast {
  id: number;
  kind: ToastKind;
  message: string;
}

/**
 * App-wide success and error notices. Load failures stay on the page
 * (kb-status / empty states); mutations report here so they survive
 * navigation and do not fight the form the user is looking at.
 */
@Injectable({ providedIn: "root" })
export class ToastStore {
  readonly items = signal<Toast[]>([]);
  private nextId = 1;
  private readonly timers = new Map<number, ReturnType<typeof setTimeout>>();

  success(message: string, ttlMs = 4000): void {
    this.push("success", message, ttlMs);
  }

  error(message: string, ttlMs = 7000): void {
    this.push("error", message, ttlMs);
  }

  dismiss(id: number): void {
    const timer = this.timers.get(id);
    if (timer !== undefined) {
      clearTimeout(timer);
      this.timers.delete(id);
    }
    this.items.update((items) => items.filter((item) => item.id !== id));
  }

  private push(kind: ToastKind, message: string, ttlMs: number): void {
    const id = this.nextId++;
    this.items.update((items) => [...items, { id, kind, message }]);
    if (ttlMs > 0) {
      this.timers.set(
        id,
        setTimeout(() => this.dismiss(id), ttlMs),
      );
    }
  }
}
