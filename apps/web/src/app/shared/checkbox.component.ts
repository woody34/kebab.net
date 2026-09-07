import { Component, input } from "@angular/core";
import { IconComponent } from "./icon.component";

/**
 * The glass checkbox: a native input for forms and keyboards, a drawn box
 * whose check strokes itself in. Host is the <label> so it keeps taking
 * part in `.consent + .consent` spacing. Project the label text.
 *
 *   <label kbCheckbox name="showSaved" [checked]="flag('showSaved')">
 *     Show the Saved filter
 *   </label>
 */
@Component({
  selector: "label[kbCheckbox]",
  imports: [IconComponent],
  host: { class: "consent" },
  template: `
    <input
      type="checkbox"
      [name]="name()"
      [checked]="checked()"
      [disabled]="disabled()"
    />
    <span class="check" aria-hidden="true">
      <kb-icon name="check" />
    </span>
    <span><ng-content /></span>
  `,
})
export class CheckboxComponent {
  readonly name = input.required<string>();
  readonly checked = input(false);
  readonly disabled = input(false);
}
