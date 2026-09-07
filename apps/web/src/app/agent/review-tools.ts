import { Signal, WritableSignal } from "@angular/core";
import { Router } from "@angular/router";
import { ReviewDetail, ReviewQueue, ReviewQueueItem } from "../models";
import { compareReviewBodies } from "../review/review-comparison";
import { DriveAction } from "../review/reviews-store.service";
import { AgentAccess, AgentTool } from "./agent-access.service";
import { fail, findArticle, json, text } from "./agent-tools";

export interface ReviewQueueHost {
  queue: Signal<ReviewQueue>;
  publishAll(): Promise<void>;
}

/** The review queue: read it, open an item, or publish everything approved. */
export function reviewQueueTools(
  host: ReviewQueueHost,
  access: AgentAccess,
  router: Router,
): AgentTool[] {
  const rows = (items: ReviewQueueItem[]) =>
    items.map((item) => ({
      articleId: item.articleId,
      slug: item.slug,
      title: item.title,
      category: item.category,
      status: item.status,
      updatedAt: item.updatedAt ?? null,
      notes: item.noteCount ?? 0,
      staleReason: item.staleReason ?? null,
    }));
  const all = (): ReviewQueueItem[] => {
    const queue = host.queue();
    return [
      ...queue.inReview,
      ...queue.awaitingPublish,
      ...queue.needsReverification,
    ];
  };
  return [
    {
      name: "list_review_queue",
      description:
        "List drafts waiting on review, approved drafts waiting to publish, and published articles that need re-verification.",
      inputSchema: { type: "object", properties: {} },
      annotations: { readOnlyHint: true },
      execute: () => {
        const queue = host.queue();
        return json({
          inReview: rows(queue.inReview),
          awaitingPublish: rows(queue.awaitingPublish),
          needsReverification: rows(queue.needsReverification),
        });
      },
    },
    {
      name: "open_review",
      description:
        "Open a review by article id, slug, or title so it can be compared and decided.",
      inputSchema: {
        type: "object",
        properties: {
          review: {
            type: "string",
            description: "Article id, slug, or title.",
          },
        },
        required: ["review"],
      },
      execute: async ({ review }) => {
        const ref = String(review ?? "").trim();
        const item =
          all().find((i) => i.articleId === ref) ?? findArticle(all(), ref);
        if (!item) {
          return fail(`Nothing in the queue matches "${ref}".`);
        }
        await router.navigate(["/reviews", item.articleId]);
        return text(`Opened the review for "${item.title}".`);
      },
    },
    {
      name: "publish_all_approved",
      description:
        "Publish every approved draft waiting in the queue. Readers see the changes immediately. The user is asked to allow it first.",
      inputSchema: { type: "object", properties: {} },
      annotations: { consequentialHint: true },
      execute: async (_args, client) => {
        const items = host.queue().awaitingPublish;
        if (items.length === 0) {
          return text("Nothing is waiting to publish.");
        }
        const allowed = await access.confirm(
          `Publish ${items.length} approved draft${items.length === 1 ? "" : "s"}`,
          items.map((item) => item.title).join("\n"),
          client.signal,
        );
        if (!allowed) {
          return fail("The user declined to publish.");
        }
        await host.publishAll();
        return text(
          `Published ${items.length} draft${items.length === 1 ? "" : "s"}.`,
        );
      },
    },
  ];
}

export interface ReviewDetailHost {
  articleId: Signal<string>;
  detail: Signal<ReviewDetail | null>;
  comment: WritableSignal<string>;
  verdict(kind: "Approve" | "RequestChanges"): Promise<void>;
  deny(): Promise<void>;
  drive(action: DriveAction): Promise<void>;
  castComment(comment: string): Promise<boolean>;
}

/**
 * One review: summarise what changed, then approve, request changes, deny,
 * or publish. Every decision goes through the page's own methods so the
 * same toasts, busy states, and validation apply, and each one asks the
 * user first.
 */
export function reviewDetailTools(
  host: ReviewDetailHost,
  access: AgentAccess,
): AgentTool[] {
  const loaded = (): ReviewDetail | null => host.detail();
  const notLoaded = () =>
    loaded() ? null : fail("The review has not loaded yet.");
  const title = (): string => loaded()?.article.title ?? host.articleId();
  const notes = (value: unknown, what: string) => {
    const comment = String(value ?? "").trim();
    return comment ? comment : fail(`${what} needs a comment for the author.`);
  };
  const decide = async (
    heading: string,
    detail: string | null,
    signal: AbortSignal,
    act: () => Promise<void>,
    done: string,
  ) => {
    const allowed = await access.confirm(heading, detail, signal);
    if (!allowed) {
      return fail("The user declined.");
    }
    await act();
    return text(done);
  };

  return [
    {
      name: "get_review_summary",
      description:
        "Summarise the open review: which sections of the article changed between the published and proposed versions, the review state, approvals, and what blocks merging.",
      inputSchema: { type: "object", properties: {} },
      annotations: { readOnlyHint: true },
      execute: () => {
        const detail = loaded();
        if (!detail) {
          return fail("The review has not loaded yet.");
        }
        const regions = compareReviewBodies(
          detail.publishedBody ?? null,
          detail.proposedBody ?? null,
        );
        return json({
          article: detail.article.title,
          category: detail.article.category,
          publishedVersion: detail.publishedVersion ?? null,
          proposedVersion: detail.proposedVersion ?? null,
          state: detail.review?.state ?? null,
          approvals: detail.review?.merge.approvals ?? [],
          approvalsRemaining: detail.review?.merge.approvalsRemaining ?? null,
          blockers: detail.review?.merge.unmetReasons ?? [],
          changedSections: regions
            .filter((r) => r.status !== "unchanged")
            .map((r) => ({ heading: r.heading, change: r.status })),
          verdicts: (detail.review?.verdicts ?? []).map((v) => ({
            kind: v.kind,
            by: v.actorName ?? v.actor,
            comment: v.comment ?? null,
            at: v.createdAt,
          })),
        });
      },
    },
    {
      name: "approve_review",
      description:
        "Approve the open review, with an optional comment. The user is asked to allow it first.",
      inputSchema: {
        type: "object",
        properties: { comment: { type: "string" } },
      },
      annotations: { consequentialHint: true },
      execute: async ({ comment }, client) =>
        notLoaded() ??
        decide(
          `Approve "${title()}"`,
          typeof comment === "string" && comment.trim() ? comment : null,
          client.signal,
          async () => {
            host.comment.set(typeof comment === "string" ? comment.trim() : "");
            await host.verdict("Approve");
          },
          `Approved "${title()}".`,
        ),
    },
    {
      name: "request_changes",
      description:
        "Send the open review back to its author with a comment explaining what to change. The user is asked to allow it first.",
      inputSchema: {
        type: "object",
        properties: { comment: { type: "string" } },
        required: ["comment"],
      },
      annotations: { consequentialHint: true },
      execute: async ({ comment }, client) => {
        const pending = notLoaded();
        if (pending) {
          return pending;
        }
        const message = notes(comment, "Requesting changes");
        if (typeof message !== "string") {
          return message;
        }
        return decide(
          `Request changes on "${title()}"`,
          message,
          client.signal,
          async () => {
            host.comment.set(message);
            await host.verdict("RequestChanges");
          },
          `Requested changes on "${title()}".`,
        );
      },
    },
    {
      name: "deny_review",
      description:
        "Reject the open review outright with a comment. The user is asked to allow it first.",
      inputSchema: {
        type: "object",
        properties: { comment: { type: "string" } },
        required: ["comment"],
      },
      annotations: { consequentialHint: true },
      execute: async ({ comment }, client) => {
        const pending = notLoaded();
        if (pending) {
          return pending;
        }
        const message = notes(comment, "Denying");
        if (typeof message !== "string") {
          return message;
        }
        return decide(
          `Deny "${title()}"`,
          message,
          client.signal,
          async () => {
            host.comment.set(message);
            await host.deny();
          },
          `Denied "${title()}".`,
        );
      },
    },
    {
      name: "publish_review",
      description:
        "Publish the approved revision of the open review so readers see it. The user is asked to allow it first.",
      inputSchema: { type: "object", properties: {} },
      annotations: { consequentialHint: true },
      execute: async (_args, client) =>
        notLoaded() ??
        decide(
          `Publish "${title()}"`,
          "Readers see the new version immediately.",
          client.signal,
          () => host.drive("publish"),
          `Published "${title()}".`,
        ),
    },
    {
      name: "comment_on_review",
      description: "Leave a comment on the open review without deciding it.",
      inputSchema: {
        type: "object",
        properties: { comment: { type: "string" } },
        required: ["comment"],
      },
      execute: async ({ comment }) => {
        const pending = notLoaded();
        if (pending) {
          return pending;
        }
        const message = notes(comment, "Commenting");
        if (typeof message !== "string") {
          return message;
        }
        return (await host.castComment(message))
          ? text(`Commented on "${title()}".`)
          : fail("The comment could not be saved.");
      },
    },
  ];
}
