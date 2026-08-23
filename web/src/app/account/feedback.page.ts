import { Component, inject, signal } from "@angular/core";
import { TenantStore } from "../tenant";
import { AdminTriageComponent } from "./admin-triage.component";

@Component({
  selector: "kb-feedback",
  imports: [AdminTriageComponent],
  template: `
    <main class="narrow">
      <h1 class="page-title">{{ tenant.copy().feedbackTitle }}</h1>
      <p class="page-lede">
        {{ tenant.copy().feedbackLede }}
      </p>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      }
      <kb-admin-triage (errored)="error.set($event)" />
    </main>
  `,
})
export class FeedbackPage {
  readonly tenant = inject(TenantStore);
  readonly error = signal<string | null>(null);
}
