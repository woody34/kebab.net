# 05 — Angular 22 APIs

**Size:** S · **Depends on:** 00 · **Blocks:** nothing

## What Angular 22.1.5 actually ships
- `@Service()` (auto-provided by default; `autoProvided: false` or a
  `factory` are the only options). A drop-in for `@Injectable({ providedIn: "root" })`.
- `injectAsync(loader, { prefetch })` and `onIdle()`: lazy-load a service's
  *code* through a dynamic import. It returns `() => Promise<T>`, so it is not
  a general replacement for `inject()`; templates need a synchronous value.
  The service must be auto-provided (`@Service()` or `providedIn: "root"`).
- `@error` exists only as a child of `@defer` (with `@placeholder` and
  `@loading`). There is no `@boundary` block in this release.

## Work
1. All 19 root services now use `@Service()`; no `Injectable` import remains.
2. `injectAsync` where it splits real weight: the assistant widget loads
   `AssistantStore` (and with it retrieval, the prompt-API and WebLLM
   adapters) on `onIdle()`; the dock renders once the store exists. Every
   other service is either needed at first paint or already lives in a
   lazy page chunk, so async injection there would add awaiting for nothing.
3. `@defer (on idle) { <kb-assistant /> } @error { … }` in the app shell:
   the widget itself leaves the main bundle and a failed chunk shows a
   one-line notice instead of a blank dock.

## Result
Main bundle 227.9 kB → 194.4 kB raw; two new lazy chunks
(assistant-widget 17.5 kB, assistant-store 14.3 kB). Verified in the
browser: the dock appears after idle, "Load AI Assistant" reaches
`phase: ready`, the panel opens with focus in the field.
