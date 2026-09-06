import { Component, inject, signal } from "@angular/core";
import { TenantStore } from "../tenant";
import { AdminTriageComponent } from "./admin-triage.component";

@Component({
  selector: "kb-feedback",
  imports: [AdminTriageComponent],
  template: `
    <main id="kb-main" class="narrow">
      <div class="page-head">
        <div>
          <h1 class="page-title">{{ tenant.copy().feedbackTitle }}</h1>
          <p class="page-lede">
            {{ tenant.copy().feedbackLede }}
          </p>
        </div>
      </div>
      @if (error()) {
        <p class="notice" role="alert">{{ error() }}</p>
      }
      <kb-admin-triage (errored)="error.set($event)" />
    </main>
  `,
})
export class FeedbackPage {
  readonly tenant = inject(TenantStore);
  readonly error = signal<string | null>(null);
}
