import { Component, signal } from "@angular/core";
import { AdminTriageComponent } from "./admin-triage.component";

@Component({
  selector: "kb-feedback",
  imports: [AdminTriageComponent],
  template: `
    <main class="narrow">
      <h1 class="page-title">Feedback</h1>
      <p class="page-lede">
        Private reader feedback, newest first. Redact anything that contains
        patient information (PHI).
      </p>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      }
      <kb-admin-triage (errored)="error.set($event)" />
    </main>
  `,
})
export class FeedbackPage {
  readonly error = signal<string | null>(null);
}
