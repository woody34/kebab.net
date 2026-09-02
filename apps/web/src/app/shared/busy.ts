import type { WritableSignal } from "@angular/core";

/** Ignore a second click while a named submit is in flight. */
export async function runExclusive(
  busy: WritableSignal<string | null>,
  id: string,
  work: () => Promise<void>,
): Promise<void> {
  if (busy() !== null) {
    return;
  }
  busy.set(id);
  try {
    await work();
  } finally {
    if (busy() === id) {
      busy.set(null);
    }
  }
}
