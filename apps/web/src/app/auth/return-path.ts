/** In-app path after login. Protocol-relative and foreign URLs stay at home. */
export function inAppPath(raw: string | null | undefined): string {
  if (
    !raw ||
    !raw.startsWith("/") ||
    raw.startsWith("//") ||
    raw.startsWith("/\\")
  ) {
    return "/";
  }
  const pathOnly = raw.split(/[?#]/, 1)[0] ?? "";
  if (pathOnly.includes("\\") || pathOnly.includes("://")) {
    return "/";
  }
  return raw;
}
