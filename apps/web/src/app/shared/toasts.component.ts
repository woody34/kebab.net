import { Component, inject } from "@angular/core";
import { ToastStore } from "./toast.service";

@Component({
  selector: "kb-toasts",
  template: `
    <div class="toasts" aria-live="polite" aria-relevant="additions">
      @for (toast of toasts.items(); track toast.id) {
        <div
          class="toast glass2"
          [class.toast-success]="toast.kind === 'success'"
          [class.toast-error]="toast.kind === 'error'"
          [attr.role]="toast.kind === 'error' ? 'alert' : 'status'"
        >
          <span class="toast-dot" aria-hidden="true"></span>
          <p>{{ toast.message }}</p>
          <button
            type="button"
            class="toast-dismiss"
            (click)="toasts.dismiss(toast.id)"
            aria-label="Dismiss notification"
          >
            ×
          </button>
        </div>
      }
    </div>
  `,
})
export class ToastsComponent {
  readonly toasts = inject(ToastStore);
}
