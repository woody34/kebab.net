import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  changedRegionCount,
  compareReviewBodies,
  normalizeForCompare,
  reviewRegions,
} from "./review-comparison.ts";

describe("review comparison", () => {
  it("splits a generated article into title and ## sections", () => {
    const regions = reviewRegions(`# Title

**Audience:** Staff

## Overview

How to file.

## Walkthrough

video
`);
    assert.deepEqual(
      regions.map((region) => region.heading),
      ["Title", "Overview", "Walkthrough"],
    );
  });

  it("treats screenshot URL churn as unchanged when the rest of the section matches", () => {
    const published = `## Walkthrough

![Open](/assets/slug/rev-1/01.png)
`;
    const proposed = `## Walkthrough

![Open](/assets/slug/rev-2/01.png)
`;
    assert.equal(normalizeForCompare(published), normalizeForCompare(proposed));
    const regions = compareReviewBodies(published, proposed);
    assert.equal(regions[0]?.status, "unchanged");
    assert.equal(changedRegionCount(regions), 0);
  });

  it("marks a rewritten walkthrough as modified and an added section as added", () => {
    const published = `## Overview

Old overview.

## Walkthrough

old player
`;
    const proposed = `## Overview

Old overview.

## Walkthrough

new player

## What's next

File the document.
`;
    const regions = compareReviewBodies(published, proposed);
    assert.equal(
      regions.find((region) => region.heading === "Overview")?.status,
      "unchanged",
    );
    assert.equal(
      regions.find((region) => region.heading === "Walkthrough")?.status,
      "modified",
    );
    assert.equal(
      regions.find((region) => region.heading === "What's next")?.status,
      "added",
    );
    assert.equal(changedRegionCount(regions), 2);
  });

  it("keeps a removed published section so reviewers can see what left", () => {
    const regions = compareReviewBodies(
      "## Prerequisites\n\nNeed access.\n",
      "## Overview\n\nHow to file.\n",
    );
    assert.equal(
      regions.find((region) => region.heading === "Prerequisites")?.status,
      "removed",
    );
  });
});
