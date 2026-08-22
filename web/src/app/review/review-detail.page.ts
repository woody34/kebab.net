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
  article: { slug: string; title: string };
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
    <section class="page">
      <p><a routerLink="/reviews">← Review queue</a></p>
      @if (session.signedOut()) {
        <p class="lede">
          Paste a session token under
          <a routerLink="/account">Account → Session</a>.
        </p>
      } @else if (loadError()) {
        <p class="error">{{ loadError() }}</p>
      } @else if (detail()) {
        @if (actionError()) {
          <p class="error">
            {{ actionError() }}
            <button type="button" class="ghost" (click)="actionError.set(null)">
              Dismiss
            </button>
          </p>
        }
        <header class="page-head">
          <div>
            <h1>{{ detail()!.article.title }}</h1>
            <p class="lede">
              {{ detail()!.review?.state ?? "No open review" }} ·
              {{ detail()!.article.slug }}
            </p>
          </div>
          <div class="row">
            @if (detail()!.review; as review) {
              <button type="button" (click)="verdict('Approve')">
                Approve
              </button>
              <button
                type="button"
                class="ghost"
                (click)="verdict('RequestChanges')"
              >
                Request changes
              </button>
              <button type="button" class="ghost" (click)="drive('reject')">
                Deny
              </button>
              @if (session.mayAdmin()) {
                <button type="button" (click)="drive('publish')">
                  {{
                    review.merge.overrideRequired ? "Publish anyway" : "Publish"
                  }}
                </button>
              }
            }
            @if (session.mayAdmin()) {
              <button type="button" class="ghost" (click)="drive('archive')">
                Archive
              </button>
            }
          </div>
        </header>
        @if (detail()!.review; as review) {
          <p>
            {{ review.merge.approvalsRemaining }} approval(s) remaining
            @if (review.merge.overrideRequired) {
              · merge gate blocked
            }
          </p>
          @if (review.merge.unmetReasons.length) {
            <ul>
              @for (reason of review.merge.unmetReasons; track reason) {
                <li>{{ reason }}</li>
              }
            </ul>
          }
          <label>
            Assignees
            <input [value]="assigneeDraft()" (input)="onAssignees($event)" />
          </label>
          <button type="button" class="ghost" (click)="saveAssignees()">
            Save assignees
          </button>
          @if (review.verdicts.length) {
            <div class="chips">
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
        }
        <label>
          <input
            type="checkbox"
            [checked]="changedOnly()"
            (change)="onChangedOnly($event)"
          />
          Restrict to changed sections
        </label>
        <div class="split">
          <section>
            <h2>Proposed</h2>
            @if (proposedView()) {
              <kb-article-body [markdown]="proposedView()!" />
            } @else {
              <p>No proposed revision.</p>
            }
          </section>
          <section>
            <h2>Published</h2>
            @if (publishedView()) {
              <kb-article-body [markdown]="publishedView()!" />
            } @else {
              <p>No published revision yet.</p>
            }
          </section>
        </div>
        <kb-version-history
          title="Version list"
          [versions]="detail()!.versions"
        />
        <section class="card">
          <h2>Audit timeline</h2>
          <ul>
            @for (
              entry of detail()!.audit;
              track entry.createdAt + entry.event
            ) {
              <li>
                {{ entry.event }} · {{ entry.createdByName || "pipeline" }} ·
                {{ entry.createdAt }}
                @if (entry.overrideReasons.length) {
                  · override: {{ entry.overrideReasons.join("; ") }}
                }
              </li>
            }
          </ul>
        </section>
      }
    </section>
  `,
  styles: [
    `
      .split {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 1rem;
      }
      @media (max-width: 900px) {
        .split {
          grid-template-columns: 1fr;
        }
      }
    `,
  ],
})
export class ReviewDetailPage {
  readonly articleId = input.required<string>();

  private readonly api = inject(ApiService);
  readonly session = inject(SessionStore);
  readonly detail = signal<ReviewDetail | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly actionError = signal<string | null>(null);
  readonly changedOnly = signal(false);
  readonly assigneeDraft = signal("");

  readonly proposedView = computed(() => this.visible("proposed"));
  readonly publishedView = computed(() => this.visible("published"));

  constructor() {
    effect(() => {
      const articleId = this.articleId();
      untracked(() => {
        this.detail.set(null);
        this.loadError.set(null);
        this.actionError.set(null);
        this.changedOnly.set(false);
        this.assigneeDraft.set("");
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
