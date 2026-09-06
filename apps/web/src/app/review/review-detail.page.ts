import {
  Component,
  HostListener,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiService, describeError, toastFailure } from "../api";
import { downloadTextFile } from "../shared/download";
import { ArticleImageSize, VersionEntry } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { ArticlesStore } from "../articles";
import { DataCache } from "../data-cache";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { SessionStore } from "../session";
import { ReviewDiffComponent } from "./review-diff.component";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import { ToastStore } from "../shared/toast";
import { KebabTitleStrategy } from "../shared/title-strategy";
import { ViewTransitions } from "../shared/view-transitions";
import { AutoGrowDirective } from "../shared/auto-grow.directive";

interface ReviewDetail {
  article: { id: string; slug: string; title: string; category: string };
  publishedBody?: string | null;
  proposedBody?: string | null;
  proposedVersion?: string | null;
  proposedSourceRunId?: string | null;
  publishedVersion?: string | null;
  images?: ArticleImageSize[];
  review?: {
    state: string;
    headRevisionId: string;
    assignees: string[];
    verdicts: {
      kind: string;
      actor: string;
      actorName?: string | null;
      comment?: string | null;
      createdAt: string;
    }[];
    merge: {
      approvals: string[];
      approvalsRemaining: number;
      unmetReasons: string[];
      overrideRequired: boolean;
    };
  } | null;
  audit: {
    event: string;
    createdAt: string;
    createdBy?: string | null;
    createdByName?: string | null;
    fromStatus?: string | null;
    toStatus?: string | null;
    overrideReasons: string[];
  }[];
  versions: VersionEntry[];
}

@Component({
  selector: "kb-review-detail",
  imports: [
    AutoGrowDirective,
    RouterLink,
    AvatarComponent,
    ReviewDiffComponent,
    StatusBlockComponent,
    SlideIndicatorDirective,
  ],
  template: `
    <main
      id="kb-main"
      class="wide"
      [class.swap-a]="vt.swap() > 0 && vt.swap() % 2 === 0"
      [class.swap-b]="vt.swap() % 2 === 1"
      [style.--swap-from]="vt.swapDir() === 'prev' ? '-56px' : '56px'"
    >
      <a routerLink="/reviews" class="back-link">← Back to queue</a>
      @if (loading()) {
        <kb-status kind="loading" title="Loading this review" />
      } @else if (loadError()) {
        <div class="glass status-card" style="margin-top: 40px">
          <kb-status
            kind="empty"
            title="Could not open this review"
            [lede]="loadError()"
          >
            <a routerLink="/reviews" class="primary">Back to the queue</a>
          </kb-status>
        </div>
      } @else if (detail()) {
        <div class="title-row">
          <h1 class="review-page-title">
            {{ detail()!.article.title }}
          </h1>
          <span class="chip" [class.ok]="stateChip() === 'Approved'">{{
            stateChip()
          }}</span>
        </div>
        <p class="page-lede">{{ byline() }}</p>
        <div class="review-grid">
          <div>
            @if (detail()!.review; as review) {
              <div class="verdict-card glass">
                <div class="verdict-top">
                  <p>
                    Needs {{ review.merge.approvalsRemaining }} more approval
                  </p>
                  <span class="page-lede">
                    {{ review.merge.approvals.length }}/{{
                      review.merge.approvals.length +
                        review.merge.approvalsRemaining
                    }}
                    approvals
                  </span>
                </div>
                <div
                  class="meter"
                  role="progressbar"
                  aria-label="Approval progress"
                  [attr.aria-valuenow]="approvalPercent()"
                  aria-valuemin="0"
                  aria-valuemax="100"
                >
                  <span [style.width.%]="approvalPercent()"></span>
                </div>
                @if (review.merge.unmetReasons.length) {
                  <ul>
                    @for (reason of review.merge.unmetReasons; track reason) {
                      <li>{{ reason }}</li>
                    }
                  </ul>
                }
                <label class="field">
                  <span>Comment</span>
                  <textarea
                    kbAutoGrow
                    rows="2"
                    placeholder="Add a comment. Required when requesting changes or denying."
                    [value]="comment()"
                    (input)="onComment($event)"
                  ></textarea>
                </label>
                <div class="verdict-actions">
                  <div class="verdict-buttons">
                    <button
                      type="button"
                      class="primary"
                      [disabled]="busy() !== null"
                      (click)="verdict('Approve')"
                    >
                      {{ busy() === "Approve" ? "Approving…" : "Approve" }}
                    </button>
                    <button
                      type="button"
                      class="secondary"
                      [disabled]="busy() !== null"
                      (click)="verdict('RequestChanges')"
                    >
                      {{
                        busy() === "RequestChanges"
                          ? "Sending…"
                          : "Request changes"
                      }}
                    </button>
                    <button
                      type="button"
                      class="deny"
                      [disabled]="busy() !== null"
                      (click)="deny()"
                    >
                      {{ busy() === "Deny" ? "Denying…" : "Deny" }}
                    </button>
                  </div>
                  @if (session.mayAdmin()) {
                    <button
                      type="button"
                      class="linkish"
                      [disabled]="busy() !== null"
                      (click)="drive('publish')"
                    >
                      {{
                        busy() === "publish"
                          ? "Publishing…"
                          : review.merge.overrideRequired
                            ? "Override & publish…"
                            : "Publish"
                      }}
                    </button>
                  }
                </div>
                @if (review.verdicts.length) {
                  <div class="chips" style="margin-top: 14px">
                    @for (
                      cast of review.verdicts;
                      track cast.actor + cast.createdAt
                    ) {
                      <span class="chip">
                        <kb-avatar tiny [name]="cast.actorName || cast.actor" />
                        {{ cast.actorName || cast.actor }} · {{ cast.kind }}
                      </span>
                    }
                  </div>
                }
              </div>
            }
            <div class="diff-toolbar">
              <div class="segmented" kbSlideIndicator="button.active">
                <button
                  type="button"
                  [class.active]="mode() === 'diff'"
                  (click)="mode.set('diff')"
                >
                  Diff
                </button>
                <button
                  type="button"
                  [class.active]="mode() === 'full'"
                  (click)="mode.set('full')"
                >
                  Full preview
                </button>
              </div>
              <div class="diff-toolbar-end">
                <label class="switch">
                  <input
                    type="checkbox"
                    [checked]="changedOnly()"
                    (change)="onChangedOnly($event)"
                  />
                  <span class="track" aria-hidden="true"></span>
                  Changed sections only
                </label>
                <div class="export-wrap">
                  <button
                    type="button"
                    class="quiet"
                    [attr.aria-expanded]="exportOpen()"
                    aria-haspopup="menu"
                    (click)="toggleExport($event)"
                  >
                    Export
                  </button>
                  @if (exportOpen()) {
                    <div class="export-menu" role="menu">
                      <button
                        type="button"
                        role="menuitem"
                        (click)="downloadProposed()"
                      >
                        Proposed markdown
                      </button>
                      <button
                        type="button"
                        role="menuitem"
                        (click)="downloadAudit()"
                      >
                        Audit log (CSV)
                      </button>
                    </div>
                  }
                </div>
              </div>
            </div>
            <kb-review-diff
              [published]="detail()!.publishedBody"
              [proposed]="detail()!.proposedBody"
              [publishedVersion]="detail()!.publishedVersion"
              [proposedVersion]="detail()!.proposedVersion"
              [changedOnly]="changedOnly()"
              [mode]="mode()"
              [images]="detail()!.images"
            />
          </div>
          <aside class="rail">
            <div class="surface-card glass flat">
              <div class="section-head">
                <h2 class="group-label">Reviewers</h2>
                <button
                  type="button"
                  class="quiet"
                  [disabled]="busy() !== null"
                  (click)="toggleAssign()"
                >
                  Assign
                </button>
              </div>
              @if (assigning()) {
                <label class="field" style="margin-top: 10px">
                  <span>Reviewers</span>
                  <input
                    [value]="assigneeDraft()"
                    (input)="onAssignees($event)"
                    placeholder="Comma-separated reviewer ids"
                  />
                </label>
                <button
                  type="button"
                  class="secondary"
                  style="margin-top: 10px"
                  [disabled]="busy() !== null"
                  (click)="saveAssignees()"
                >
                  {{ busy() === "assignees" ? "Saving…" : "Save" }}
                </button>
              } @else if (detail()!.review?.assignees?.length) {
                <div class="chips" style="margin-top: 10px">
                  @for (uid of detail()!.review!.assignees; track uid) {
                    <span class="chip outline">{{ uid }}</span>
                  }
                </div>
              } @else {
                <p class="page-lede" style="margin-top: 10px">
                  No reviewers assigned.
                </p>
              }
            </div>
            <div class="surface-card glass flat">
              <h2 class="group-label">Versions</h2>
              <div class="version-rail">
                @if (proposalRow(); as proposal) {
                  <div class="version-rail-row current">
                    <span>{{ proposal.label }}</span>
                    <span class="chip">{{ proposal.chip }}</span>
                  </div>
                }
                @for (
                  entry of publishedRows();
                  track entry.publishedAt + (entry.version ?? "")
                ) {
                  <div class="version-rail-row">
                    <span>
                      {{ versionLabel(entry.version) }}
                      @if (entry.current) {
                        (live)
                      }
                    </span>
                    <span class="chip ok">Published</span>
                  </div>
                }
                @if (!proposalRow() && publishedRows().length === 0) {
                  <p class="page-lede" style="margin-top: 8px">
                    No versions yet.
                  </p>
                }
              </div>
            </div>
            @if (session.mayAdmin()) {
              <button
                type="button"
                class="danger-quiet"
                [disabled]="busy() !== null"
                (click)="drive('archive')"
              >
                {{ busy() === "archive" ? "Archiving…" : "Archive" }}
              </button>
            }
          </aside>
        </div>
      }
    </main>
  `,
})
export class ReviewDetailPage {
  readonly vt = inject(ViewTransitions);
  readonly articleId = input.required<string>();

  private readonly api = inject(ApiService);
  private readonly articles = inject(ArticlesStore);
  private readonly kbCache = inject(DataCache).scope("kb");
  private readonly reviews = inject(DataCache).scope("reviews");
  private readonly toasts = inject(ToastStore);
  readonly session = inject(SessionStore);
  readonly detail = signal<ReviewDetail | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly loading = signal(true);
  readonly changedOnly = signal(true);
  readonly mode = signal<"diff" | "full">("diff");
  readonly assigneeDraft = signal("");
  readonly assigning = signal(false);
  readonly comment = signal("");
  readonly exportOpen = signal(false);
  readonly busy = signal<string | null>(null);

  readonly approvalPercent = computed(() => {
    const review = this.detail()?.review;
    if (!review) return 0;
    const have = review.merge.approvals.length;
    const need = have + review.merge.approvalsRemaining;
    return need === 0 ? 100 : Math.round((have / need) * 100);
  });

  private readonly titles = inject(KebabTitleStrategy);

  constructor() {
    effect(() => {
      const title = this.detail()?.article.title;
      if (title) {
        this.titles.setPageTitle(`Review: ${title}`);
      }
    });
    effect(() => {
      const articleId = this.articleId();
      untracked(() => {
        this.detail.set(null);
        this.loadError.set(null);
        this.loading.set(true);
        this.changedOnly.set(true);
        this.mode.set("diff");
        this.assigneeDraft.set("");
        this.assigning.set(false);
        this.comment.set("");
        this.exportOpen.set(false);
        void this.load(articleId);
      });
    });
  }

  stateChip(): string {
    const state = this.detail()?.review?.state;
    switch (state) {
      case "Open":
      case "Changes Requested":
        return "In review";
      case "Approved":
        return "Approved";
      case "Merged":
        return "Published";
      case "Closed":
        return "Closed";
      default:
        return "No open review";
    }
  }

  byline(): string {
    const detail = this.detail();
    if (!detail) {
      return "";
    }
    const parts = [detail.article.category];
    if (detail.proposedVersion) {
      parts.push(`proposal v${detail.proposedVersion}`);
    }
    if (detail.proposedSourceRunId) {
      parts.push(`capture ${detail.proposedSourceRunId}`);
    } else if (detail.article.slug) {
      parts.push(detail.article.slug);
    }
    return parts.join(" · ");
  }

  proposalRow(): { label: string; chip: string } | null {
    const detail = this.detail();
    const review = detail?.review;
    if (!review || review.state === "Merged" || review.state === "Closed") {
      return null;
    }
    const version = detail?.proposedVersion;
    return {
      label: version ? `v${version} proposal` : "Current proposal",
      chip: review.state === "Approved" ? "Approved" : "In review",
    };
  }

  publishedRows(): VersionEntry[] {
    return this.detail()?.versions ?? [];
  }

  versionLabel(version: string | null | undefined): string {
    return version ? `v${version}` : "unversioned";
  }

  onChangedOnly(event: Event): void {
    this.changedOnly.set((event.target as HTMLInputElement).checked);
  }

  onAssignees(event: Event): void {
    this.assigneeDraft.set((event.target as HTMLInputElement).value);
  }

  onComment(event: Event): void {
    this.comment.set((event.target as HTMLTextAreaElement).value);
  }

  toggleAssign(): void {
    this.assigning.update((open) => !open);
  }

  toggleExport(event: Event): void {
    event.stopPropagation();
    this.exportOpen.update((open) => !open);
  }

  @HostListener("document:click")
  closeExport(): void {
    this.exportOpen.set(false);
  }

  async saveAssignees(): Promise<void> {
    const uids = this.assigneeDraft()
      .split(",")
      .map((uid) => uid.trim())
      .filter(Boolean);
    await runExclusive(this.busy, "assignees", async () => {
      try {
        await this.api.put(`/api/reviews/${this.articleId()}/assignees`, {
          uids,
        });
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.assigning.set(false);
      this.reviews.invalidate();
      this.toasts.success("Assignees saved.");
      await this.load(this.articleId(), { quiet: true });
    });
  }

  async verdict(kind: "Approve" | "RequestChanges"): Promise<void> {
    if (kind === "RequestChanges" && !this.comment().trim()) {
      this.toasts.error("A comment is required when requesting changes.");
      return;
    }
    await runExclusive(this.busy, kind, async () => {
      try {
        await this.api.post(`/api/reviews/${this.articleId()}/verdicts`, {
          kind,
          comment: this.comment() || null,
        });
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      this.reviews.invalidate();
      if (kind === "Approve") {
        await this.drive("approve", { nested: true });
        return;
      }
      this.toasts.success("Changes requested.");
      await this.load(this.articleId(), { quiet: true });
    });
  }

  async deny(): Promise<void> {
    if (!this.comment().trim()) {
      this.toasts.error("A comment is required when denying.");
      return;
    }
    await runExclusive(this.busy, "Deny", async () => {
      try {
        await this.api.post(`/api/reviews/${this.articleId()}/verdicts`, {
          kind: "Comment",
          comment: this.comment(),
        });
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      await this.drive("reject", { nested: true });
    });
  }

  async drive(
    action: "approve" | "reject" | "publish" | "archive",
    options?: { nested?: boolean },
  ): Promise<void> {
    const run = async () => {
      const body =
        action === "approve"
          ? { revisionId: this.detail()?.review?.headRevisionId }
          : {};
      try {
        await this.api.post(
          `/api/articles/${this.articleId()}/${action}`,
          body,
        );
      } catch (cause) {
        toastFailure(this.toasts, cause);
        return;
      }
      // Any decision changes this review and can change what readers see;
      // drop both caches so the queue, this detail, and the knowledge base
      // are re-read on next view.
      this.reviews.invalidate();
      this.kbCache.invalidate();
      switch (action) {
        case "approve":
          this.toasts.success("Revision approved.");
          break;
        case "reject":
          this.toasts.success("Revision denied.");
          break;
        case "publish":
          this.toasts.success("Article published.");
          await this.articles.refresh();
          break;
        case "archive":
          this.toasts.success("Article archived.");
          break;
      }
      await this.load(this.articleId(), { quiet: true });
    };
    if (options?.nested) {
      await run();
      return;
    }
    await runExclusive(this.busy, action, run);
  }

  private async load(
    articleId: string,
    options?: { quiet?: boolean },
  ): Promise<void> {
    const path = `/api/reviews/${encodeURIComponent(articleId)}`;
    const apply = (detail: ReviewDetail) => {
      this.detail.set(detail);
      this.assigneeDraft.set(detail.review?.assignees.join(", ") ?? "");
      this.loadError.set(null);
    };
    const cached = this.reviews.peek<ReviewDetail>(path);
    if (cached) {
      apply(cached.value);
      this.loading.set(false);
      if (cached.fresh) {
        return;
      }
    } else if (!options?.quiet) {
      this.loading.set(true);
    }
    try {
      apply(await this.reviews.get<ReviewDetail>(path));
    } catch (cause) {
      if (!cached) {
        this.loadError.set(describeError(cause));
      }
    } finally {
      this.loading.set(false);
    }
  }

  downloadProposed(): void {
    this.exportOpen.set(false);
    const body = this.detail()?.proposedBody;
    if (!body) {
      this.toasts.error("There is no proposed revision to export.");
      return;
    }
    downloadTextFile(
      body,
      `${this.detail()!.article.slug || "proposal"}.md`,
      "text/markdown",
    );
    this.toasts.success("Download started.");
  }

  downloadAudit(): void {
    this.exportOpen.set(false);
    const rows = [
      [
        "event",
        "createdAt",
        "createdBy",
        "fromStatus",
        "toStatus",
        "overrideReasons",
      ],
      ...this.detail()!.audit.map((entry) => [
        entry.event,
        entry.createdAt,
        entry.createdByName || entry.createdBy || "",
        entry.fromStatus || "",
        entry.toStatus || "",
        entry.overrideReasons.join("; "),
      ]),
    ];
    const csv = rows.map((row) => row.map(csvCell).join(",")).join("\n");
    downloadTextFile(
      csv,
      `${this.detail()!.article.slug || "review"}-audit.csv`,
      "text/csv",
    );
    this.toasts.success("Download started.");
  }
}

function csvCell(value: string): string {
  if (/[",\n]/.test(value)) {
    return `"${value.replaceAll('"', '""')}"`;
  }
  return value;
}
