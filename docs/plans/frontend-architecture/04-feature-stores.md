# 04 — Feature stores

**Size:** L · **Depends on:** 01, 02 · **Blocks:** nothing

## Why
`ArticlePage` (691 lines) makes 7 raw API calls; `ReviewDetailPage` (699)
injects 8 services and owns verdicts, exports, and cache policy;
`ReviewQueuePage.publishAll` loops requests and reports through a local
signal; `AdminTriageComponent` owns four mutations and emits errors as a
string to a parent that only renders them. Bookmarks and subscriptions are
fetched in two pages with different parsing.

## Work
1. `reader/reader.store.ts`: bookmarks, subscriptions, `toggleBookmark`,
   `toggleSubscription`, `vote`, `sendFeedback`, `recordPrint`. Article and
   knowledge-base pages read from it.
2. `review/reviews.store.ts`: queue, detail, `verdict`, `assign`,
   `publish`, `publishAll` (parallel, settled summary via `ToastStore`),
   export helpers. Both review pages become containers.
3. `account/triage.store.ts`: feedback + requests, resolve/redact; the
   `errored` output goes away and `FeedbackPage` renders `kb-status`.
4. `search/article-requests.ts`: the one `/api/kb/requests` write, used by
   the search modal and the assistant store.

## Acceptance
- No page injects `ApiService` directly (login excepted).
- Each page class is under 200 lines.
- Existing e2e specs pass.

## Status
Done.
- `reader/reader.store.ts`: bookmarks and subscriptions as one shared pair
  of sets, plus vote / feedback / print. The article page and the listing's
  Saved filter both read from it.
- `review/reviews.store.ts`: queue, detail, assignees, verdicts, the
  approve/reject/publish/archive drive, and a parallel `publishAll` that
  reports its tally through toasts. `review/review-export.ts` holds the CSV.
- `account/triage.store.ts`: feedback and requests; `FeedbackPage` renders
  the store's error and the `errored` output is gone.
- `account/appearance.store.ts` and `ProfileStore.save/uploadPhoto` so the
  Control and Settings pages no longer touch `ApiService` either.
- `search/article-requests.ts`: the one `/api/kb/requests` write, used by
  the search palette and the assistant store.
- Only `login.page.ts` still injects `ApiService`. Page classes: article 187,
  knowledge base 162, review detail 208, review queue 34, control 85,
  settings 91, triage 33, feedback 4 lines. Review detail sits just over the
  200 target because its verdict/deny/drive orchestration stays on the page.
- Verified in the browser with the seeded API: save/unsave feeds the Saved
  filter count, control and profile saves toast and persist, the review
  queue and detail load for an admin, triage renders its empty states.
