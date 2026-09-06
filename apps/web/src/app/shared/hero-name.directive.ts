import {
  DestroyRef,
  Directive,
  ElementRef,
  effect,
  inject,
  input,
} from "@angular/core";

/**
 * Gives the host a `view-transition-name` only while it is on screen.
 *
 * A shared-element morph from an element that has been scrolled out of view
 * flies in from far outside the viewport, over the toolbar. Dropping the name
 * while the element is off screen makes the browser fall back to a plain
 * fade for that hop. The name is applied eagerly so a freshly rendered
 * element is captured; the observer only ever removes it.
 */
@Directive({ selector: "[kbHeroName]" })
export class HeroNameDirective {
  readonly name = input<string | null>(null, { alias: "kbHeroName" });

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private visible = true;

  constructor() {
    const element = this.host.nativeElement;
    const observer = new IntersectionObserver(
      ([entry]) => {
        this.visible = entry?.isIntersecting ?? true;
        this.apply();
      },
      // Treat anything under the floating toolbar as off screen too.
      { rootMargin: "-72px 0px 0px 0px", threshold: 0.2 },
    );
    observer.observe(element);
    inject(DestroyRef).onDestroy(() => observer.disconnect());
    effect(() => {
      this.name();
      this.apply();
    });
  }

  private apply(): void {
    const name = this.name();
    this.host.nativeElement.style.viewTransitionName =
      name && this.visible ? name : "";
  }
}
