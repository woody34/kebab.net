/** Keep a download filename inside this app: no path segments or reserved chars. */
export function sanitizeDownloadName(name: string): string {
  const basename = name.replaceAll("\\", "/").split("/").pop()?.trim() ?? "";
  const cleaned =
    basename
      .replace(/[^\w.-]+/g, "-")
      .replace(/^\.+/g, "")
      .replace(/-+/g, "-")
      .replace(/^-+/, "") || "download";
  return cleaned.slice(0, 180);
}

/**
 * Trigger a client-side file save. Object URLs stay alive long enough for
 * Safari to finish the download, then revoke. Callers that navigate away
 * before then still leak at most one blob URL until the timer fires.
 */
export function downloadTextFile(
  contents: string,
  filename: string,
  mime: string,
): void {
  const blob = new Blob([contents], { type: `${mime};charset=utf-8` });
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = sanitizeDownloadName(filename);
  link.rel = "noopener";
  link.style.display = "none";
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
