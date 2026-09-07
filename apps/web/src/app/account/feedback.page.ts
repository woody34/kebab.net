import { Component, inject } from "@angular/core";
import { TenantStore } from "../tenant.service";
import { AdminTriageComponent } from "./admin-triage.component";
import { StatusBlockComponent } from "../shared/status-block.component";
import { TriageStore } from "./triage-store.service";

@Component({
  selector: "kb-feedback",
  imports: [AdminTriageComponent, StatusBlockComponent],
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
      @if (triage.error(); as message) {
        <kb-status kind="error" [title]="message" />
      }
      <kb-admin-triage />
    </main>
  `,
})
export class FeedbackPage {
  readonly tenant = inject(TenantStore);
  readonly triage = inject(TriageStore);
}
