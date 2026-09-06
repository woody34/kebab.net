import { Component, booleanAttribute, computed, input } from "@angular/core";
import { derivativeUrl, safeUrl } from "../markdown/safe-markdown";

/**
 * Avatars render at 40px, 80px at most on a retina display. The smallest
 * derivative the assets endpoint offers is plenty and a fraction of the
 * upload, which is the same right-sizing article screenshots get.
 */
const AVATAR_WIDTH = 360;

/**
 * Round avatar: shows the profile photo when a safe URL is available,
 * otherwise falls back to initials (server-supplied where the API provides
 * them, derived from the name where it does not).
 */
@Component({
  selector: "kb-avatar",
  template: `
    <span
      class="avatar"
      [class.tiny]="tiny()"
      [style.backgroundImage]="backgroundImage()"
    >
      @if (!backgroundImage()) {
        {{ shownInitials() }}
      }
    </span>
  `,
})
export class AvatarComponent {
  readonly name = input("");
  readonly initials = input<string | null | undefined>(null);
  readonly photoUrl = input<string | null | undefined>(null);
  readonly tiny = input(false, { transform: booleanAttribute });

  readonly backgroundImage = computed(() => {
    const url = safeUrl(this.photoUrl());
    if (!url) {
      return null;
    }
    const sized = url.startsWith("/assets/")
      ? derivativeUrl(url.split("?")[0] ?? url, AVATAR_WIDTH)
      : url;
    return `url("${sized}")`;
  });

  readonly shownInitials = computed(
    () => this.initials() ?? initialsFor(this.name()),
  );
}

function initialsFor(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean);
  const first = parts[0]?.[0];
  if (!first) {
    return "?";
  }
  const last = parts.length > 1 ? (parts[parts.length - 1]?.[0] ?? "") : "";
  return (first + last).toUpperCase();
}
