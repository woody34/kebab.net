import { accounts } from "../support/env.ts";
import { human } from "../support/humanize.ts";
import { signIn } from "../support/login.ts";
import { expect, test } from "../support/recorder.ts";

test("captures Complete a review", async ({ page, docs }) => {
  const recorder = await docs.begin({
    title: "Complete a review",
    audience: "Reviewers and admins",
    slug: "complete-a-review",
    category: "Getting Started",
    tags: ["getting-started", "review"],
    version: "1.0",
    lastReviewed: today(),
    overview:
      "Use each part of Review to compare a proposal with the live article, cast a verdict, and publish when the merge gate is met.",
    prerequisites: [
      "A Reviewer or Admin account. Readers never see Review.",
      "At least one article with a revision in review.",
    ],
    complianceNote:
      "Review comments are part of the audit trail. Do not paste patient information into the comment box.",
    whatsNext:
      "The name and photo on a published byline come from Configure your profile, and only when you consent to show them.",
    relatedSlugs: ["access-the-knowledge-base", "configure-your-profile"],
  });

  await signIn(page, accounts.reviewer);
  await page.goto("/reviews");
  await expect(page.getByRole("heading", { name: "Review queue" })).toBeVisible();
  await expect(page.locator("a.queue-row").first()).toBeVisible();
  await recorder.step({
    id: "queue",
    label: "Open the Review queue",
    screenshotFilename: "01-review-queue.png",
    caption:
      "Choose Review in the primary navigation. The queue has three sections, oldest first.\n\n- In review — proposals waiting for a human verdict. Each row shows category, when it was submitted, an In review chip, and a note count when comments exist.\n- Approved — awaiting publish — the merge gate is met, but readers still see the previous published revision until an admin publishes. Admins get Publish all on this section.\n- Needs re-verification — published articles whose automated check is failing or skipped, or whose review is overdue. The chip states the stale reason.",
    narration:
      "The Review queue has three sections: in review, approved and waiting to publish, and published articles that need re-verification.",
  });

  await human.click(page.locator("a.queue-row").first());
  await expect(page.locator("h1.review-page-title")).toBeVisible();
  await recorder.step({
    id: "proposal",
    label: "Open a proposal",
    screenshotFilename: "02-review-detail.png",
    caption:
      "Select a row to open that article's review. The title sits next to a status chip (In review, Approved, Published, or Closed). The lede under the title is category, proposal version, and the capture id. Back to queue returns to the list.",
    narration:
      "Open a row to see the proposal. The chip next to the title is the derived review state.",
  });

  await expect(page.locator(".verdict-card")).toBeVisible();
  await recorder.step({
    id: "verdict",
    label: "Read the verdict card",
    screenshotFilename: "03-verdict-card.png",
    caption:
      "The verdict card is the merge gate for this proposal.\n\n- Needs N more approval — how many standing approvals are still required. The bar is approvals already held versus the policy minimum (one by default).\n- Unmet reasons — why the proposal cannot publish yet, for example a remaining approval or a reviewer who requested changes.\n- Comment — optional on Approve; required on Request changes and Deny. A later comment never dismisses a standing approval; only a new Request changes or Approve from that reviewer replaces their last opinion.\n- Approve — records your approval and, when the gate is met, moves the revision to Approved.\n- Request changes — blocks publish while that opinion stands. Write what must change so the next capture can address it.\n- Deny — rejects the revision. A comment is required.\n- Publish / Override and publish — admins only. Publish is offered when the gate is met. Override and publish is offered when it is not; use it only when shipping without the remaining approvals is intentional.\n\nChips under the buttons list who already cast a verdict and which kind.",
    narration:
      "The verdict card shows how many approvals remain. Approve, request changes, or deny. Comments are required when requesting changes or denying.",
  });

  await human.click(page.getByRole("button", { name: "Diff" }));
  await expect(page.getByText(/changed section/)).toBeVisible();
  await recorder.step({
    id: "diff",
    label: "Compare Diff and Full preview",
    screenshotFilename: "04-diff-preview.png",
    caption:
      "Diff and Full preview sit under the verdict card.\n\n- Diff — one region per article heading. Changed sections only is on by default, so unchanged Overview or Steps stay hidden. Each changed region is Added, Removed, or Modified and opens to published on the left and proposed on the right. Turn Changed sections only off to walk the whole article side by side.\n- Full preview — the proposed revision rendered as readers will see it after publish, with no published column.\n- Export — Proposed markdown downloads the incoming body. Audit log (CSV) downloads the status transitions for this article.",
    narration:
      "Diff shows only changed sections by default. Switch to Full preview to see the article as a reader will.",
  });

  await human.click(page.getByRole("button", { name: "Assign" }));
  await expect(page.getByPlaceholder("Comma-separated reviewer ids")).toBeVisible();
  await recorder.step({
    id: "rail",
    label: "Assign reviewers and check versions",
    screenshotFilename: "05-reviewers-rail.png",
    caption:
      "The right rail has two cards.\n\n- Reviewers — people asked to look at this proposal. Assign, enter comma-separated reviewer ids, then Save. An empty list means anyone with the Reviewer role may still open the queue and cast a verdict.\n- Versions — the current proposal (In review or Approved) above previously published revisions. The live published version is marked Published.\n\nAdmins also see Archive under the rail. Archiving removes the article from the reader; it is not a substitute for Deny on a single bad proposal.",
    narration:
      "Assign reviewers on the right rail, and check which version is the live published one.",
  });
  await human.click(page.getByRole("button", { name: "Assign" }));

  await human.fill(
    page.locator(".verdict-card textarea"),
    "Looks correct — approving from the living-docs capture.",
  );
  await recorder.step({
    id: "complete",
    label: "Cast a verdict and publish",
    screenshotFilename: "06-complete-review.png",
    caption:
      "Work top to bottom: read the unmet reasons, inspect Diff (then Full preview if you want the reader view), write a comment when you are requesting changes or denying, then Approve, Request changes, or Deny.\n\nWhen the status chip reads Approved, an admin publishes from the proposal (Publish) or from the queue (Publish all). Until then, readers still see the previous published revision, or nothing if the article has never been published.",
    narration:
      "When you are ready, approve, request changes, or deny. An admin publishes after the merge gate is met.",
  });
});

function today(): string {
  return new Date().toISOString().slice(0, 10);
}
