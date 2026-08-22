import { Component, booleanAttribute, computed, input } from "@angular/core";
import { safeUrl } from "../markdown/safe-markdown";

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
    return url ? `url("${url}")` : null;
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
