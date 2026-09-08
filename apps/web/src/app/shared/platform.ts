/** Which modifier the platform uses for app shortcuts: ⌘ on a Mac, Ctrl elsewhere. */
export type ShortcutModifier = "Meta" | "Control";

interface PlatformHints {
  userAgentData?: { platform?: string };
  platform?: string;
  userAgent?: string;
}

export function isApplePlatform(
  nav: PlatformHints | null | undefined,
): boolean {
  const platform = nav?.userAgentData?.platform ?? nav?.platform ?? "";
  if (/mac|iphone|ipad|ipod/i.test(platform)) {
    return true;
  }
  return !platform && /Mac|iPhone|iPad/i.test(nav?.userAgent ?? "");
}

export function shortcutModifier(
  nav: PlatformHints | null | undefined,
): ShortcutModifier {
  return isApplePlatform(nav) ? "Meta" : "Control";
}
