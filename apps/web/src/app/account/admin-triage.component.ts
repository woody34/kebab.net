import { Component, inject, signal } from "@angular/core";
import { RouterLink } from "@angular/router";
import { relativeWhen } from "../models";
import { runExclusive } from "../shared/busy";
import { StatusBlockComponent } from "../shared/status-block.component";
import { BusyButtonComponent } from "../shared/busy-button.component";
import { RequestResolution, TriageStore } from "./triage-store.service";

/**
 * Admin-only triage surface: feedback and article-request queues, read
 * from and written through TriageStore. The host page shows the store's
 * error banner.
 */
@Component({
  selector: "kb-admin-triage",
  imports: [RouterLink, StatusBlockComponent, BusyButtonComponent],
  template: `
    <div class="list-card glass">
      @if (loading()) {
        <kb-status kind="loading" title="Loading reader feedback" />
      } @else if (feedback().length === 0) {
        <kb-status
          kind="empty"
          layout="list"
          title="No reader notes"
          lede="Private comments from article pages land here for triage. Redact anything that contains patient information."
        />
      } @else {
        @for (item of feedback(); track item.id) {
          <article class="list-row triage-row">
            <div>
              <p class="quote">{{ item.body }}</p>
              <p class="page-lede">
                <a [routerLink]="['/articles', item.articleSlug]">{{
                  item.articleSlug
                }}</a>
                @if (item.createdAt) {
                  · {{ relativeWhen(item.createdAt) }}
                }
                @if (item.resolvedAt) {
                  · resolved
                }
                @if (item.redactedAt) {
                  · redacted
                }
              </p>
            </div>
            @if (!item.redactedAt && !item.resolvedAt) {
              <div class="feedback-actions">
                <button
                  kbBusyButton
                  type="button"
                  class="quiet"
                  [key]="item.id + ':resolve'"
                  [busy]="busy()"
                  idle="Resolve"
                  active="Resolving…"
                  (click)="resolveFeedback(item.id)"
                ></button>
                <button
                  kbBusyButton
                  type="button"
                  class="danger-quiet"
                  [key]="item.id + ':redact'"
                  [busy]="busy()"
                  idle="Redact"
                  active="Redacting…"
                  (click)="redact(item.id)"
                ></button>
              </div>
            }
          </article>
        }
      }
    </div>
    <section class="queue-section">
      <div class="section-head">
        <div>
          <h2 class="group-label">Article requests</h2>
          <p class="page-lede">
            Zero-result searches where the reader asked for an article.
            Requesters are notified on publish.
          </p>
        </div>
      </div>
      <div class="list-card glass">
        @if (loading()) {
          <kb-status kind="loading" title="Loading article requests" />
        } @else if (requests().length === 0) {
          <kb-status
            kind="empty"
            layout="list"
            title="No article requests"
            lede="Readers can request a topic when search finds nothing."
          />
        } @else {
          @for (item of requests(); track item.id) {
            <article class="list-row triage-row">
              <div>
                <p class="quote">{{ item.title }}</p>
                <p class="page-lede">“{{ item.reason }}” · {{ item.status }}</p>
              </div>
              @if (!item.redactedAt) {
                <div class="feedback-actions">
                  @if (item.status === "queued") {
                    <button
                      kbBusyButton
                      type="button"
                      class="primary"
                      [key]="item.id + ':start'"
                      [busy]="busy()"
                      idle="Start article"
                      active="Starting…"
                      (click)="resolveRequest(item.id, 'in_progress')"
                    ></button>
                  }
                  @if (item.status !== "fulfilled") {
                    <button
                      kbBusyButton
                      type="button"
                      class="quiet"
                      [key]="item.id + ':fulfil'"
                      [busy]="busy()"
                      idle="Fulfil"
                      active="Updating…"
                      (click)="resolveRequest(item.id, 'fulfilled')"
                    ></button>
                  }
                  <button
                    kbBusyButton
                    type="button"
                    class="danger-quiet"
                    [key]="item.id + ':redact-request'"
                    [busy]="busy()"
                    idle="Redact"
                    active="Redacting…"
                    (click)="redactRequest(item.id)"
                  ></button>
                </div>
              }
            </article>
          }
        }
      </div>
    </section>
  `,
})
export class AdminTriageComponent {
  private readonly triage = inject(TriageStore);
  readonly feedback = this.triage.feedback;
  readonly requests = this.triage.requests;
  readonly loading = this.triage.loading;
  readonly busy = signal<string | null>(null);
  readonly relativeWhen = relativeWhen;

  redact(id: string): Promise<void> {
    return runExclusive(this.busy, `${id}:redact`, () =>
      this.triage.redactFeedback(id).then(() => undefined),
    );
  }

  resolveFeedback(id: string): Promise<void> {
    return runExclusive(this.busy, `${id}:resolve`, () =>
      this.triage.resolveFeedback(id).then(() => undefined),
    );
  }

  resolveRequest(id: string, status: RequestResolution): Promise<void> {
    const key = status === "in_progress" ? `${id}:start` : `${id}:fulfil`;
    return runExclusive(this.busy, key, () =>
      this.triage.resolveRequest(id, status).then(() => undefined),
    );
  }

  redactRequest(id: string): Promise<void> {
    return runExclusive(this.busy, `${id}:redact-request`, () =>
      this.triage.redactRequest(id).then(() => undefined),
    );
  }
}
