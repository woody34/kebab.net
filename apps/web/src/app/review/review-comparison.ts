export type RegionStatus = "unchanged" | "added" | "removed" | "modified";

export interface ReviewRegion {
  /** Stable key: two sections may share a heading, so position is part of it. */
  id: string;
  heading: string;
  status: RegionStatus;
  published: string;
  proposed: string;
}

/** Split a generated article body into root `##` sections (plus the H1 title). */
export function reviewRegions(
  markdown: string,
): { heading: string; body: string }[] {
  const trimmed = markdown.trim();
  if (!trimmed) {
    return [];
  }
  return trimmed
    .split(/(?=^## )/m)
    .map((chunk) => chunk.trim())
    .filter(Boolean)
    .map((body) => {
      const line = body.split("\n", 1)[0] ?? "";
      const heading = line.replace(/^#+\s+/, "").trim() || "Title";
      return { heading, body };
    });
}

/**
 * Asset URLs embed revision ids, so a re-capture of the same walkthrough
 * looks like every screenshot changed unless those URLs are normalized first.
 */
export function normalizeForCompare(markdown: string): string {
  return markdown
    .replace(/!\[[^\]]*]\([^)]+\)/g, "![](asset)")
    .replace(/"src"\s*:\s*"[^"]+"/g, '"src":"asset"');
}

export function compareReviewBodies(
  published: string | null | undefined,
  proposed: string | null | undefined,
): ReviewRegion[] {
  const left = reviewRegions(published ?? "");
  const right = reviewRegions(proposed ?? "");
  const publishedByName = new Map(
    left.map((region) => [region.heading, region]),
  );
  const seen = new Set<string>();
  const regions: Omit<ReviewRegion, "id">[] = [];

  for (const region of right) {
    seen.add(region.heading);
    const prior = publishedByName.get(region.heading);
    if (!prior) {
      regions.push({
        heading: region.heading,
        status: "added",
        published: "",
        proposed: region.body,
      });
      continue;
    }
    const unchanged =
      normalizeForCompare(prior.body) === normalizeForCompare(region.body);
    regions.push({
      heading: region.heading,
      status: unchanged ? "unchanged" : "modified",
      published: prior.body,
      proposed: region.body,
    });
  }

  for (const region of left) {
    if (seen.has(region.heading)) {
      continue;
    }
    regions.push({
      heading: region.heading,
      status: "removed",
      published: region.body,
      proposed: "",
    });
  }

  return regions.map((region, index) => ({
    ...region,
    id: `${index}:${region.heading}`,
  }));
}

export function changedRegionCount(regions: ReviewRegion[]): number {
  return regions.filter((region) => region.status !== "unchanged").length;
}
