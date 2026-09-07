import { Component, input, model } from "@angular/core";
import { FormCheckboxControl } from "@angular/forms/signals";
import { IconComponent } from "./icon.component";

/**
 * The glass checkbox: a native input for forms and keyboards, a drawn box
 * whose check strokes itself in. Host is the <label> so it keeps taking
 * part in `.consent + .consent` spacing. Project the label text.
 *
 * `checked` is a model rather than an input so signal forms can bind it,
 * which is the whole of the FormCheckboxControl contract:
 *
 *   <label kbCheckbox [formField]="profile.displayConsent">
 *     Show my name on articles I approve
 *   </label>
 *
 * A caller with no form still binds it one way, as before.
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
      (change)="checked.set($any($event.target).checked)"
    />
    <span class="check" aria-hidden="true">
      <kb-icon name="check" />
    </span>
    <span><ng-content /></span>
  `,
})
export class CheckboxComponent implements FormCheckboxControl {
  readonly name = input("");
  readonly checked = model(false);
  readonly disabled = input(false);
}
