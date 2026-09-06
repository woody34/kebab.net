import {
  AfterViewInit,
  Directive,
  ElementRef,
  HostListener,
  inject,
} from "@angular/core";

/**
 * A textarea that grows with its content. The `rows` attribute stays the
 * minimum; the box then follows the text so nothing has to be scrolled
 * inside a small field while writing.
 */
@Directive({ selector: "textarea[kbAutoGrow]" })
export class AutoGrowDirective implements AfterViewInit {
  private readonly host = inject<ElementRef<HTMLTextAreaElement>>(ElementRef);

  ngAfterViewInit(): void {
    this.fit();
  }

  @HostListener("input")
  onInput(): void {
    this.fit();
  }

  private fit(): void {
    const box = this.host.nativeElement;
    box.style.height = "auto";
    box.style.height = `${box.scrollHeight + 2}px`;
  }
}
