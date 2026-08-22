import {
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
} from "@angular/core";
import { RouterLink } from "@angular/router";
import { ApiService, describeError } from "../api";
import { ArticleBodyComponent } from "../markdown/article-body.component";
import { VersionEntry } from "../models";
import { AvatarComponent } from "../shared/avatar.component";
import { VersionHistoryComponent } from "../shared/version-history.component";
import { SessionStore } from "../session";

interface ReviewDetail {
  article: { id: string; slug: string; title: string; category: string };
  publishedBody?: string | null;
  proposedBody?: string | null;
  review?: {
    state: string;
    headRevisionId: string;
    assignees: string[];
    verdicts: {
      kind: string;
      actor: string;
      actorName?: string | null;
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
    createdByName?: string | null;
    overrideReasons: string[];
  }[];
  versions: VersionEntry[];
}

@Component({
  selector: "kb-review-detail",
  imports: [
    RouterLink,
    ArticleBodyComponent,
    AvatarComponent,
    VersionHistoryComponent,
  ],
  template: `
    <main class="wide">
      <a routerLink="/reviews">← Back to queue</a>
      @if (loadError()) {
        <p class="error">{{ loadError() }}</p>
      } @else if (detail()) {
        @if (actionError()) {
          <p class="error">
            {{ actionError() }}
            <button
              type="button"
              class="linkish"
              (click)="actionError.set(null)"
            >
              Dismiss
            </button>
          </p>
        }
        <div class="meta-row" style="margin-top: 14px">
          <h1 class="page-title" style="font-size: 24px">
            {{ detail()!.article.title }}
          </h1>
          <span class="chip">{{
            detail()!.review?.state ?? "No open review"
          }}</span>
        </div>
        <p class="page-lede">
          {{ detail()!.article.category }} · {{ detail()!.article.slug }}
        </p>
        <div class="review-grid">
          <div>
            @if (detail()!.review; as review) {
              <div class="verdict-card">
                <div class="verdict-top">
                  <p>
                    Needs {{ review.merge.approvalsRemaining }} more approval
                    <span class="page-lede">
                      ({{ review.merge.approvals.length }}/{{
                        review.merge.approvals.length +
                          review.merge.approvalsRemaining
                      }})
                    </span>
                  </p>
                  <div class="meter">
                    <span [style.width.%]="approvalPercent()"></span>
                  </div>
                </div>
                @if (review.merge.unmetReasons.length) {
                  <ul>
                    @for (reason of review.merge.unmetReasons; track reason) {
                      <li>{{ reason }}</li>
                    }
                  </ul>
                }
                <label class="field" style="margin-top: 14px">
                  <span>Comment</span>
                  <textarea
                    rows="2"
                    placeholder="Add a comment — required when requesting changes or denying"
                    [value]="comment()"
                    (input)="onComment($event)"
                  ></textarea>
                </label>
                <div
                  style="display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-top: 14px; flex-wrap: wrap"
                >
                  <div style="display: flex; gap: 8px; flex-wrap: wrap">
                    <button
                      type="button"
                      class="primary"
                      (click)="verdict('Approve')"
                    >
                      Approve
                    </button>
                    <button
                      type="button"
                      class="secondary"
                      (click)="verdict('RequestChanges')"
                    >
                      Request changes
                    </button>
                    <button
                      type="button"
                      class="deny"
                      (click)="drive('reject')"
                    >
                      Deny
                    </button>
                  </div>
                  @if (session.mayAdmin()) {
                    <button
                      type="button"
                      class="linkish"
                      (click)="drive('publish')"
                    >
                      {{
                        review.merge.overrideRequired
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
              <div class="segmented">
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
              <label
                style="display: flex; align-items: center; gap: 6px; font-size: 12.5px"
              >
                <input
                  type="checkbox"
                  [checked]="changedOnly()"
                  (change)="onChangedOnly($event)"
                />
                Changed sections only
              </label>
            </div>
            @if (mode() === "diff") {
              <div class="surface-card" style="margin-top: 10px">
                <div class="split">
                  <section>
                    <p class="eyebrow">Published</p>
                    @if (publishedView()) {
                      <kb-article-body [markdown]="publishedView()!" />
                    } @else {
                      <p class="empty">No published revision yet.</p>
                    }
                  </section>
                  <section>
                    <p class="eyebrow">Proposed</p>
                    @if (proposedView()) {
                      <kb-article-body [markdown]="proposedView()!" />
                    } @else {
                      <p class="empty">No proposed revision.</p>
                    }
                  </section>
                </div>
              </div>
            } @else {
              <div class="surface-card pad" style="margin-top: 10px">
                @if (proposedView()) {
                  <kb-article-body [markdown]="proposedView()!" />
                } @else {
                  <p class="empty">No proposed revision.</p>
                }
              </div>
            }
          </div>
          <aside class="rail">
            <div class="surface-card">
              <div class="section-head">
                <h2 class="group-label">Reviewers</h2>
                <button type="button" class="quiet" (click)="saveAssignees()">
                  Assign
                </button>
              </div>
              <label class="field" style="margin-top: 10px">
                <span>Assignee uids</span>
                <input
                  [value]="assigneeDraft()"
                  (input)="onAssignees($event)"
                  placeholder="uid, uid"
                />
              </label>
              @if (!detail()!.review?.assignees?.length) {
                <p class="page-lede" style="margin-top: 10px">
                  No reviewers assigned.
                </p>
              }
            </div>
            <div class="surface-card">
              <h2 class="group-label">Versions</h2>
              <kb-version-history
                title="Version list"
                [versions]="detail()!.versions"
              />
            </div>
            @if (session.mayAdmin()) {
              <button
                type="button"
                class="danger-quiet"
                (click)="drive('archive')"
              >
                Archive
              </button>
            }
          </aside>
        </div>
      }
    </main>
  `,
})
export class ReviewDetailPage {
  readonly articleId = input.required<string>();

  private readonly api = inject(ApiService);
  readonly session = inject(SessionStore);
  readonly detail = signal<ReviewDetail | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly changedOnly = signal(true);
  readonly mode = signal<"diff" | "full">("diff");
  readonly assigneeDraft = signal("");
  readonly comment = signal("");

  readonly proposedView = computed(() => this.visible("proposed"));
  readonly publishedView = computed(() => this.visible("published"));
  readonly approvalPercent = computed(() => {
    const review = this.detail()?.review;
    if (!review) return 0;
    const have = review.merge.approvals.length;
    const need = have + review.merge.approvalsRemaining;
    return need === 0 ? 100 : Math.round((have / need) * 100);
  });

  constructor() {
    effect(() => {
      const articleId = this.articleId();
      untracked(() => {
        this.detail.set(null);
        this.loadError.set(null);
        this.actionError.set(null);
        this.changedOnly.set(true);
        this.mode.set("diff");
        this.assigneeDraft.set("");
        this.comment.set("");
        void this.load(articleId);
      });
    });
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

  async saveAssignees(): Promise<void> {
    const uids = this.assigneeDraft()
      .split(",")
      .map((uid) => uid.trim())
      .filter(Boolean);
    try {
      await this.api.put(`/api/reviews/${this.articleId()}/assignees`, {
        uids,
      });
    } catch (cause) {
      this.actionError.set(describeError(cause));
      return;
    }
    await this.load(this.articleId());
  }

  async verdict(kind: "Approve" | "RequestChanges"): Promise<void> {
    try {
      await this.api.post(`/api/reviews/${this.articleId()}/verdicts`, {
        kind,
        comment: this.comment() || null,
      });
    } catch (cause) {
      this.actionError.set(describeError(cause));
      return;
    }
    if (kind === "Approve") {
      await this.drive("approve");
      return;
    }
    await this.load(this.articleId());
  }

  async drive(
    action: "approve" | "reject" | "publish" | "archive",
  ): Promise<void> {
    const body =
      action === "approve"
        ? { revisionId: this.detail()?.review?.headRevisionId }
        : {};
    try {
      await this.api.post(`/api/articles/${this.articleId()}/${action}`, body);
    } catch (cause) {
      this.actionError.set(describeError(cause));
      return;
    }
    await this.load(this.articleId());
  }

  private visible(side: "proposed" | "published"): string | null {
    const detail = this.detail();
    if (!detail) {
      return null;
    }
    const own =
      (side === "proposed" ? detail.proposedBody : detail.publishedBody) ??
      null;
    if (!own || !this.changedOnly()) {
      return own;
    }
    const other =
      (side === "proposed" ? detail.publishedBody : detail.proposedBody) ?? "";
    return changedSections(own, other);
  }

  private async load(articleId: string): Promise<void> {
    try {
      const detail = await this.api.get<ReviewDetail>(
        `/api/reviews/${encodeURIComponent(articleId)}`,
      );
      this.detail.set(detail);
      this.assigneeDraft.set(detail.review?.assignees.join(", ") ?? "");
    } catch (cause) {
      this.loadError.set(describeError(cause));
    }
  }
}

function changedSections(source: string, other: string): string {
  const theirs = new Map(
    sections(other).map((section) => [section.heading, section.body]),
  );
  return sections(source)
    .filter((section) => theirs.get(section.heading) !== section.body)
    .map((section) => section.raw)
    .join("\n\n");
}

function sections(
  markdown: string,
): { heading: string; body: string; raw: string }[] {
  const chunks = markdown.split(/(?=^#{1,3} )/m).filter(Boolean);
  return chunks.map((raw) => {
    const newline = raw.indexOf("\n");
    const heading = (newline < 0 ? raw : raw.slice(0, newline)).trim();
    return { heading, body: raw.trim(), raw };
  });
}
