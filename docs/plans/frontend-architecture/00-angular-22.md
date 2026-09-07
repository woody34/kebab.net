# 00 — Upgrade Angular 19 → 22

**Size:** S · **Depends on:** nothing · **Blocks:** 01–04

## Why
No component declares `changeDetection`, so every signal write runs default
change detection over the whole tree. Angular 22 is the current major; the
upgrade also brings `linkedSignal`, `resource`, `afterRenderEffect`, and
`host:` metadata as the default authoring style that later tasks rely on.

## Work
1. `ng update` through 20, 21, 22 (`@angular/core`, `@angular/cli`,
   `@angular/build`), matching `typescript`, `zone.js`, `rxjs`.
2. Run the migrations the CLI offers (control flow, `inject()`, signal
   inputs are already done; accept anything else it proposes).
3. Confirm whether v22 makes `OnPush` the default for the app's components.
   If it does not, add `changeDetection: ChangeDetectionStrategy.OnPush` to
   every component (23 of them) explicitly.
4. Convert zero-argument template methods that recompute per pass to
   `computed()`: `stateChip`, `byline`, `proposalRow`, `publishedRows`,
   `versionLabel` (review-detail), `meta`, `publishedMeta`, `notes`
   (review-queue), `opened` (review-diff).

## Acceptance
- `npm run build`, `npm run lint`, `npm test` pass on Angular 22.
- Every component is `OnPush` (by default or explicitly).
- No zero-arg method calls remain in templates for derived data.
