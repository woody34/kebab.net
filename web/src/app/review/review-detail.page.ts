import { CommonModule } from "@angular/common";
import { Component, computed, inject, signal } from "@angular/core";
import { ActivatedRoute, RouterLink } from "@angular/router";
import { ArticleBodyComponent } from "../markdown/article-body.component";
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
      comment?: string | null;
      createdAt: string;
    }[];
    merge: {
      approvals: string[];
      changesRequested: string[];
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
  versions: {
    version?: string | null;
    publishedAt: string;
    current: boolean;
  }[];
}

@Component({
  selector: "kb-review-detail",
  standalone: true,
  imports: [CommonModule, RouterLink, ArticleBodyComponent],
  template: `
    <section class="page">
      <p><a routerLink="/reviews">← Review queue</a></p>
      @if (error()) {
        <p class="error">{{ error() }}</p>
      } @else if (detail()) {
        <header class="page-head">
          <div>
            <h1>{{ detail()!.article.title }}</h1>
            <p class="lede">
              {{ detail()!.review?.state ?? "No open review" }} ·
              {{ detail()!.article.slug }}
            </p>
          </div>
          <div class="row">
            <button type="button" (click)="verdict('Approve')">Approve</button>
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
                  detail()!.review?.merge?.overrideRequired
                    ? "Publish anyway"
                    : "Publish"
                }}
              </button>
              <button type="button" class="ghost" (click)="drive('archive')">
                Archive
              </button>
            }
          </div>
        </header>
        @if (detail()!.review?.merge; as merge) {
          <p>
            {{ merge.approvalsRemaining }} approval(s) remaining
            @if (merge.overrideRequired) {
              · merge gate blocked
            }
          </p>
          @if (merge.unmetReasons.length) {
            <ul>
              @for (reason of merge.unmetReasons; track reason) {
                <li>{{ reason }}</li>
              }
            </ul>
          }
        }
        <label>
          Assignees
          <input [value]="assigneeDraft()" (input)="onAssignees($event)" />
        </label>
        <button type="button" class="ghost" (click)="saveAssignees()">
          Save assignees
        </button>
        @if (detail()!.review?.verdicts?.length) {
          <div class="chips">
            @for (
              cast of detail()!.review!.verdicts;
              track cast.actor + cast.createdAt
            ) {
              <span class="chip">
                <span class="avatar tiny">{{
                  initials(cast.actorName || cast.actor)
                }}</span>
                {{ cast.actorName || cast.actor }} · {{ cast.kind }}
              </span>
            }
          </div>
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
        @if (detail()!.versions.length) {
          <section class="card">
            <h2>Version list</h2>
            <ul>
              @for (version of detail()!.versions; track version.publishedAt) {
                <li>
                  {{ version.version || "unversioned" }} ·
                  {{ version.publishedAt }}
                </li>
              }
            </ul>
          </section>
        }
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
  private readonly route = inject(ActivatedRoute);
  readonly session = inject(SessionStore);
  readonly detail = signal<ReviewDetail | null>(null);
  readonly error = signal<string | null>(null);
  readonly changedOnly = signal(false);
  readonly assigneeDraft = signal("");

  readonly proposedView = computed(() =>
    this.visible(this.detail()?.proposedBody ?? null),
  );
  readonly publishedView = computed(() =>
    this.visible(this.detail()?.publishedBody ?? null),
  );

  constructor() {
    void this.load();
  }

  onChangedOnly(event: Event): void {
    this.changedOnly.set((event.target as HTMLInputElement).checked);
  }

  onAssignees(event: Event): void {
    this.assigneeDraft.set((event.target as HTMLInputElement).value);
  }

  async saveAssignees(): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get("articleId");
    const uids = this.assigneeDraft()
      .split(",")
      .map((uid) => uid.trim())
      .filter(Boolean);
    const response = await fetch(`/api/reviews/${articleId}/assignees`, {
      method: "PUT",
      headers: this.session.headers(),
      body: JSON.stringify({ uids }),
    });
    if (!response.ok) {
      this.error.set("Could not update assignees.");
      return;
    }
    await this.load();
  }

  initials(name: string): string {
    const parts = name.trim().split(/\s+/);
    if (!parts[0]) return "?";
    return parts.length === 1
      ? parts[0][0]!.toUpperCase()
      : (parts[0][0]! + parts[parts.length - 1]![0]!).toUpperCase();
  }

  async verdict(kind: "Approve" | "RequestChanges"): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get("articleId");
    const response = await fetch(`/api/reviews/${articleId}/verdicts`, {
      method: "POST",
      headers: this.session.headers(),
      body: JSON.stringify({ kind }),
    });
    if (!response.ok) {
      this.error.set("That verdict was rejected.");
      return;
    }
    if (kind === "Approve") {
      await this.drive("approve");
      return;
    }
    await this.load();
  }

  async drive(
    action: "approve" | "reject" | "publish" | "archive",
  ): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get("articleId");
    const body =
      action === "approve"
        ? JSON.stringify({ revisionId: this.detail()?.review?.headRevisionId })
        : "{}";
    const response = await fetch(`/api/articles/${articleId}/${action}`, {
      method: "POST",
      headers: this.session.headers(),
      body,
    });
    if (!response.ok) {
      this.error.set("That action was rejected.");
      return;
    }
    await this.load();
  }

  private visible(markdown: string | null): string | null {
    if (!markdown) return markdown;
    if (!this.changedOnly()) return markdown;
    const other =
      markdown === this.detail()?.proposedBody
        ? (this.detail()?.publishedBody ?? "")
        : (this.detail()?.proposedBody ?? "");
    return changedSections(markdown, other);
  }

  private async load(): Promise<void> {
    const articleId = this.route.snapshot.paramMap.get("articleId");
    const response = await fetch(`/api/reviews/${articleId}`, {
      headers: this.session.headers(),
    });
    if (!response.ok) {
      this.error.set("Could not load this review.");
      return;
    }
    const detail = (await response.json()) as ReviewDetail;
    this.detail.set(detail);
    this.assigneeDraft.set(detail.review?.assignees.join(", ") ?? "");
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
