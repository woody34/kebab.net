import {
  Component,
  ElementRef,
  HostListener,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from "@angular/core";
import { Presence } from "./presence";

export interface SelectOption<T extends string = string> {
  value: T;
  label: string;
}

let nextId = 0;

/**
 * A glass replacement for a native <select>: a pill trigger that opens a
 * popover listbox styled like the toolbar menus. Keyboard follows the
 * listbox pattern (arrows move, Enter/Space choose, Escape closes) and
 * focus returns to the trigger when the menu closes.
 */
@Component({
  selector: "kb-select",
  template: `
    <button
      #trigger
      type="button"
      class="select-trigger"
      [class.open]="pop.active()"
      role="combobox"
      aria-haspopup="listbox"
      [attr.aria-expanded]="pop.active()"
      [attr.aria-label]="label()"
      [attr.aria-controls]="pop.mounted() ? listId : null"
      [attr.aria-activedescendant]="pop.active() ? optionId(highlight()) : null"
      (click)="toggle($event)"
      (keydown)="onKeydown($event)"
    >
      <span>{{ current()?.label }}</span>
      <svg
        aria-hidden="true"
        width="14"
        height="14"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        stroke-width="2.4"
        stroke-linecap="round"
        stroke-linejoin="round"
      >
        <path d="M6 9l6 6 6-6" />
      </svg>
    </button>
    @if (pop.mounted()) {
      <div
        class="pop select-menu"
        [class.closing]="pop.closing()"
        role="listbox"
        [id]="listId"
        [attr.aria-label]="label()"
        (click)="$event.stopPropagation()"
      >
        @for (option of options(); track option.value; let i = $index) {
          <button
            type="button"
            class="menu-item select-option"
            role="option"
            [id]="optionId(i)"
            [class.highlight]="i === highlight()"
            [attr.aria-selected]="option.value === value()"
            (mouseenter)="highlight.set(i)"
            (click)="choose(option.value)"
          >
            <span class="grow">{{ option.label }}</span>
            <span class="select-check" aria-hidden="true">
              @if (option.value === value()) {
                <svg
                  aria-hidden="true"
                  width="14"
                  height="14"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  stroke-width="2.6"
                  stroke-linecap="round"
                  stroke-linejoin="round"
                >
                  <path d="M5 12l4.5 4.5L19 7" />
                </svg>
              }
            </span>
          </button>
        }
      </div>
    }
  `,
  host: { class: "select", "(click)": "$event.stopPropagation()" },
})
export class GlassSelectComponent<T extends string = string> {
  readonly options = input.required<SelectOption<T>[]>();
  readonly value = input.required<T>();
  readonly label = input<string>("");
  readonly valueChange = output<T>();

  readonly pop = new Presence(140);
  readonly highlight = signal(0);
  readonly listId = `kb-select-${nextId++}`;

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly trigger =
    viewChild.required<ElementRef<HTMLButtonElement>>("trigger");

  readonly current = computed(() =>
    this.options().find((option) => option.value === this.value()),
  );

  optionId(index: number): string {
    return `${this.listId}-${index}`;
  }

  toggle(event: Event): void {
    event.stopPropagation();
    if (this.pop.active()) {
      this.close();
    } else {
      this.open();
    }
  }

  open(): void {
    const index = this.options().findIndex(
      (option) => option.value === this.value(),
    );
    this.highlight.set(Math.max(0, index));
    this.pop.show();
  }

  close(): void {
    this.pop.hide();
  }

  choose(value: T): void {
    this.close();
    this.trigger().nativeElement.focus();
    if (value !== this.value()) {
      this.valueChange.emit(value);
    }
  }

  onKeydown(event: KeyboardEvent): void {
    const count = this.options().length;
    const open = this.pop.active();
    switch (event.key) {
      case "ArrowDown":
      case "ArrowUp": {
        event.preventDefault();
        if (!open) {
          this.open();
          return;
        }
        const step = event.key === "ArrowDown" ? 1 : -1;
        this.highlight.update((i) => (i + step + count) % count);
        return;
      }
      case "Home":
      case "End":
        if (open) {
          event.preventDefault();
          this.highlight.set(event.key === "Home" ? 0 : count - 1);
        }
        return;
      case "Enter":
      case " ":
        event.preventDefault();
        if (open) {
          this.choose(this.options()[this.highlight()].value);
        } else {
          this.open();
        }
        return;
      case "Escape":
        if (open) {
          event.stopPropagation();
          this.close();
        }
        return;
      case "Tab":
        if (open) {
          this.close();
        }
        return;
    }
  }

  @HostListener("document:click")
  onDocumentClick(): void {
    this.close();
  }

  @HostListener("focusout", ["$event"])
  onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (next && !this.host.nativeElement.contains(next)) {
      this.close();
    }
  }
}
