import {
  Component,
  computed,
  effect,
  linkedSignal,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { downloadTextFile } from "../shared/download";
import { VersionEntry } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { DriveAction, ReviewsStore } from "./reviews-store.service";
import { auditCsv } from "./review-export";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { SessionStore } from "../session.service";
import { ReviewDiffComponent } from "./review-diff.component";
import { SlideIndicatorDirective } from "../shared/slide-indicator.directive";
import { ToastStore } from "../shared/toast.service";
import { KebabTitleStrategy } from "../shared/title-strategy.service";
import { ViewTransitions } from "../shared/view-transitions.service";
import { AutoGrowDirective } from "../shared/auto-grow.directive";
import { BusyButtonComponent } from "../shared/busy-button.component";
import { DismissableDirective } from "../shared/dismissable.directive";
import { AgentAccess } from "../agent/agent-access.service";
import { reviewDetailTools } from "../agent/review-tools";

@Component({
  selector: "kb-review-detail",
  imports: [
    AutoGrowDirective,
    RouterLink,
    AvatarComponent,
    ReviewDiffComponent,
    StatusBlockComponent,
    SlideIndicatorDirective,
    BusyButtonComponent,
    DismissableDirective,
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
                      kbBusyButton
                      type="button"
                      class="primary"
                      key="Approve"
                      [busy]="busy()"
                      idle="Approve"
                      active="Approving…"
                      (click)="verdict('Approve')"
                    ></button>
                    <button
                      kbBusyButton
                      type="button"
                      class="secondary"
                      key="RequestChanges"
                      [busy]="busy()"
                      idle="Request changes"
                      active="Sending…"
                      (click)="verdict('RequestChanges')"
                    ></button>
                    <button
                      kbBusyButton
                      type="button"
                      class="deny"
                      key="Deny"
                      [busy]="busy()"
                      idle="Deny"
                      active="Denying…"
                      (click)="deny()"
                    ></button>
                  </div>
                  @if (session.mayAdmin()) {
                    <button
                      kbBusyButton
                      type="button"
                      class="linkish"
                      key="publish"
                      [busy]="busy()"
                      [idle]="
                        review.merge.overrideRequired
                          ? 'Override & publish…'
                          : 'Publish'
                      "
                      active="Publishing…"
                      (click)="drive('publish')"
                    ></button>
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
                    #exportButton
                    type="button"
                    class="quiet"
                    [attr.aria-expanded]="exportOpen()"
                    aria-haspopup="menu"
                    (click)="exportOpen.update((open) => !open)"
                  >
                    Export
                  </button>
                  @if (exportOpen()) {
                    <div
                      class="export-menu"
                      role="menu"
                      kbDismissable
                      [dismissIgnore]="exportButton"
                      (dismissed)="exportOpen.set(false)"
                    >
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
                  kbBusyButton
                  type="button"
                  class="secondary"
                  style="margin-top: 10px"
                  key="assignees"
                  [busy]="busy()"
                  idle="Save"
                  active="Saving…"
                  (click)="saveAssignees()"
                ></button>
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
                kbBusyButton
                type="button"
                class="danger-quiet"
                key="archive"
                [busy]="busy()"
                idle="Archive"
                active="Archiving…"
                (click)="drive('archive')"
              ></button>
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

  private readonly reviews = inject(ReviewsStore);
  private readonly toasts = inject(ToastStore);
  readonly session = inject(SessionStore);
  readonly detail = this.reviews.detail;
  readonly loadError = this.reviews.detailError;
  readonly loading = this.reviews.detailLoading;
  readonly changedOnly = signal(true);
  readonly mode = signal<"diff" | "full">("diff");
  /** Editable copy of the assignees; follows the record until edited. */
  readonly assigneeDraft = linkedSignal(
    () => this.detail()?.review?.assignees.join(", ") ?? "",
  );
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
    const access = inject(AgentAccess);
    access.expose(reviewDetailTools(this, access));
    access.describePage(() => {
      const detail = this.detail();
      return {
        kind: "review",
        articleId: this.articleId(),
        title: detail?.article.title ?? null,
        category: detail?.article.category ?? null,
        state: detail?.review?.state ?? null,
        approvalsRemaining: detail?.review?.merge.approvalsRemaining ?? null,
        blockers: detail?.review?.merge.unmetReasons ?? [],
      };
    });
    effect(() => {
      const title = this.detail()?.article.title;
      if (title) {
        this.titles.setPageTitle(`Review: ${title}`);
      }
    });
    effect(() => {
      const articleId = this.articleId();
      untracked(() => {
        this.changedOnly.set(true);
        this.mode.set("diff");
        this.assigning.set(false);
        this.comment.set("");
        this.exportOpen.set(false);
        this.reviews.select(articleId);
      });
    });
  }

  readonly stateChip = computed(() => {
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
  });

  readonly byline = computed(() => {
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
  });

  readonly proposalRow = computed<{ label: string; chip: string } | null>(
    () => {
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
    },
  );

  readonly publishedRows = computed<VersionEntry[]>(
    () => this.detail()?.versions ?? [],
  );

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

  async saveAssignees(): Promise<void> {
    const uids = this.assigneeDraft()
      .split(",")
      .map((uid) => uid.trim())
      .filter(Boolean);
    await runExclusive(this.busy, "assignees", async () => {
      if (await this.reviews.saveAssignees(this.articleId(), uids)) {
        this.assigning.set(false);
      }
    });
  }

  async verdict(kind: "Approve" | "RequestChanges"): Promise<void> {
    if (kind === "RequestChanges" && !this.comment().trim()) {
      this.toasts.error("A comment is required when requesting changes.");
      return;
    }
    const id = this.articleId();
    await runExclusive(this.busy, kind, async () => {
      const cast = await this.reviews.castVerdict(
        id,
        kind,
        this.comment() || null,
      );
      if (!cast) {
        return;
      }
      if (kind === "Approve") {
        await this.reviews.drive(id, "approve");
        return;
      }
      this.toasts.success("Changes requested.");
    });
  }

  async deny(): Promise<void> {
    if (!this.comment().trim()) {
      this.toasts.error("A comment is required when denying.");
      return;
    }
    const id = this.articleId();
    await runExclusive(this.busy, "Deny", async () => {
      if (await this.reviews.castVerdict(id, "Comment", this.comment())) {
        await this.reviews.drive(id, "reject");
      }
    });
  }

  /** A note for the author that decides nothing; used by the agent tools. */
  castComment(comment: string): Promise<boolean> {
    return this.reviews.castVerdict(this.articleId(), "Comment", comment);
  }

  drive(action: DriveAction): Promise<void> {
    return runExclusive(this.busy, action, () =>
      this.reviews.drive(this.articleId(), action).then(() => undefined),
    );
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
    const detail = this.detail();
    if (!detail) {
      return;
    }
    downloadTextFile(
      auditCsv(detail),
      `${detail.article.slug || "review"}-audit.csv`,
      "text/csv",
    );
    this.toasts.success("Download started.");
  }
}
