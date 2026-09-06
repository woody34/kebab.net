# 14 — Re-audit and compare

**Size:** S · **Depends on:** everything

## Work
1. Re-run the sweep from task 00 against a production build.
2. Compare against the recorded baseline, per route and per audit.
3. Confirm each of these specifically:
   - `unsized-images` passes
   - `image-delivery-insight` savings on `/articles/:slug` near zero
   - `label-content-name-mismatch` passes
   - `meta-description` passes on all 8 routes
   - `errors-in-console` passes — no favicon 404, no CSP warning, no
     `/_images/` 404
   - `landmark-one-main` and `heading-order` pass
   - `aria-allowed-attr` on `/control` — **not ours**, but confirm the
     accessibility thread landed it
4. Record final scores in the README.

## Expected shape of the result
Accessibility should reach 100 on all routes once the parallel thread's
`/control` fix lands. SEO should reach 100. Performance on a production build
will be dominated by whatever remains after the dev-server noise disappears —
the article page's image weight is the only genuine performance defect the
audit found, so that route should converge with the others.
