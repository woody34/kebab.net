import { Injectable, inject } from "@angular/core";
import { Meta, Title } from "@angular/platform-browser";
import { RouterStateSnapshot, TitleStrategy } from "@angular/router";
import { TenantStore } from "../tenant";

/**
 * Every page needs a title that describes it (WCAG 2.4.2), and a router
 * navigation does not reload the document, so the title has to be set on the
 * way in. Route titles name the page; the tenant name gives it context in a
 * tab strip or a bookmark list. Detail pages overwrite the placeholder with
 * the record's own name once it loads.
 *
 * The description rides along for the same reason: a single-page app keeps
 * whatever `<meta name="description">` the shell shipped with unless someone
 * updates it per route. It is read by link unfurls and crawlers rather than by
 * users, so it is a one-line summary of the page, not a second title.
 */
@Injectable({ providedIn: "root" })
export class KebabTitleStrategy extends TitleStrategy {
  private readonly title = inject(Title);
  private readonly meta = inject(Meta);
  private readonly tenant = inject(TenantStore);

  override updateTitle(snapshot: RouterStateSnapshot): void {
    this.title.setTitle(pageTitle(this.buildTitle(snapshot), this.siteName()));
    this.setDescription(routeDescription(snapshot));
  }

  /** Detail pages call this once the record they route to has arrived. */
  setPageTitle(page: string): void {
    this.title.setTitle(pageTitle(page, this.siteName()));
  }

  /**
   * Detail pages call this with the record's own summary. Long bodies get
   * trimmed on a word boundary — a description past roughly 160 characters is
   * truncated by every consumer anyway, usually mid-word.
   */
  setPageDescription(description: string | null | undefined): void {
    this.setDescription(description ?? undefined);
  }

  private setDescription(description: string | undefined): void {
    const content = summarize(description) ?? this.fallbackDescription();
    this.meta.updateTag({ name: "description", content });
  }

  private fallbackDescription(): string {
    return `Verified, reviewed documentation for ${this.siteName()}.`;
  }

  private siteName(): string {
    return this.tenant.copy().companyName || "Knowledge Base";
  }
}

function pageTitle(page: string | undefined, site: string): string {
  return page && page !== site ? `${page} · ${site}` : site;
}

/**
 * Walks to the deepest activated route so a child's description wins over its
 * parent's, mirroring how `TitleStrategy.buildTitle` resolves titles.
 */
function routeDescription(snapshot: RouterStateSnapshot): string | undefined {
  let route = snapshot.root;
  let description: string | undefined;
  while (route) {
    const candidate = route.data["description"];
    if (typeof candidate === "string" && candidate) {
      description = candidate;
    }
    route = route.firstChild!;
  }
  return description;
}

const MAX_DESCRIPTION = 160;

function summarize(text: string | undefined): string | undefined {
  const collapsed = (text ?? "").replace(/\s+/g, " ").trim();
  if (!collapsed) {
    return undefined;
  }
  if (collapsed.length <= MAX_DESCRIPTION) {
    return collapsed;
  }
  const clipped = collapsed.slice(0, MAX_DESCRIPTION - 1);
  const lastSpace = clipped.lastIndexOf(" ");
  return `${(lastSpace > 40 ? clipped.slice(0, lastSpace) : clipped).trimEnd()}…`;
}
