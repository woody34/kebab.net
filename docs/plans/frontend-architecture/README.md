# Frontend architecture clean-up

Source: component-design audit of `apps/web` (Sep 2026). Tasks run in
order; each file records its acceptance criteria and status.

| # | Task | Size | Status |
|---|---|---|---|
| 00 | [Upgrade Angular 19 → 22](00-angular-22.md) | S | done |
| 01 | [One load path: `latest()` guard + `CacheScope.load()`](01-load-path.md) | M | done |
| 02 | [Shared UI: busy button, icon, status error, models, guards](02-shared-ui.md) | M | done |
| 03 | [Overlays: `kbDismissable` + `kbFocusTrap`](03-overlays.md) | M | done |
| 04 | [Feature stores: reader, reviews, triage](04-feature-stores.md) | L | done |

| 05 | [Angular 22 APIs: `@Service`, `injectAsync`, `@defer`/`@error`](05-angular-22-apis.md) | S | done |

Not scheduled (noted in the audit, not requested): splitting the assistant
widget and store; component-scoped styles; angular-eslint template rules.
