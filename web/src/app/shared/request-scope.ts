import { DestroyRef } from "@angular/core";

/**
 * One abort controller for in-flight work on a page: starting a new upload
 * cancels the previous one, and destroying the page cancels whatever is open.
 */
export class RequestScope {
  private current: AbortController | null = null;

  constructor(destroyRef: DestroyRef) {
    destroyRef.onDestroy(() => this.abort());
  }

  signal(): AbortSignal {
    this.abort();
    this.current = new AbortController();
    return this.current.signal;
  }

  abort(): void {
    this.current?.abort();
    this.current = null;
  }
}
