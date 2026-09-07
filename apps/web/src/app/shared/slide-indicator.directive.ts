import {
  DestroyRef,
  Directive,
  ElementRef,
  OnInit,
  inject,
  input,
} from "@angular/core";

/**
 * One highlight pill that glides between the active items of a list instead
 * of each item toggling its own background.
 *
 * Apply to the positioned container that holds the items. The directive
 * prepends a `.slide-indicator` span, then re-measures the current active
 * element whenever the container's DOM changes (RouterLinkActive toggling a
 * class, items appearing or collapsing, labels changing) or it resizes. The
 * first placement snaps; later moves animate via the `.settled` class.
 */
@Directive({ selector: "[kbSlideIndicator]" })
export class SlideIndicatorDirective implements OnInit {
  /** CSS selector for the active item inside the host. */
  readonly activeSelector = input("a.active", { alias: "kbSlideIndicator" });

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly destroyRef = inject(DestroyRef);
  private indicator!: HTMLSpanElement;
  private frame = 0;
  private placed = false;

  ngOnInit(): void {
    const host = this.host.nativeElement;
    this.indicator = document.createElement("span");
    this.indicator.className = "slide-indicator";
    this.indicator.setAttribute("aria-hidden", "true");
    host.prepend(this.indicator);

    const mutations = new MutationObserver((records) => {
      if (records.some((record) => record.target !== this.indicator)) {
        this.schedule();
      }
    });
    mutations.observe(host, {
      attributes: true,
      attributeFilter: ["class", "inert"],
      childList: true,
      subtree: true,
      characterData: true,
    });
    const resize = new ResizeObserver(() => this.schedule());
    resize.observe(host);

    this.destroyRef.onDestroy(() => {
      mutations.disconnect();
      resize.disconnect();
      cancelAnimationFrame(this.frame);
    });
    this.schedule();
  }

  private schedule(): void {
    cancelAnimationFrame(this.frame);
    this.frame = requestAnimationFrame(() => this.measure());
  }

  private measure(): void {
    const host = this.host.nativeElement;
    const selector = this.activeSelector() || "a.active";
    const active = host.querySelector<HTMLElement>(selector);
    // An active item inside a collapsed (inert) section is still in the DOM
    // but not on screen; the pill must not sit where it used to be.
    if (!active || active.closest("[inert]")) {
      // Fade out where it is; the next active item slides from here.
      this.indicator.classList.remove("on");
      return;
    }
    const hostRect = host.getBoundingClientRect();
    const rect = active.getBoundingClientRect();
    const x = rect.left - hostRect.left + host.scrollLeft - host.clientLeft;
    const y = rect.top - hostRect.top + host.scrollTop - host.clientTop;
    const style = this.indicator.style;
    style.transform = `translate(${x}px, ${y}px)`;
    style.width = `${rect.width}px`;
    style.height = `${rect.height}px`;
    this.indicator.classList.add("on");
    if (!this.placed) {
      this.placed = true;
      requestAnimationFrame(() => this.indicator.classList.add("settled"));
    }
  }
}
