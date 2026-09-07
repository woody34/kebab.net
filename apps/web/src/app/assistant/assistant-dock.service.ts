import { Service, signal } from "@angular/core";

/**
 * The one way to open the assistant panel from outside the widget: the
 * widget owns the panel, and watches this counter.
 */
@Service()
export class AssistantDock {
  readonly openRequests = signal(0);

  open(): void {
    this.openRequests.update((n) => n + 1);
  }
}
