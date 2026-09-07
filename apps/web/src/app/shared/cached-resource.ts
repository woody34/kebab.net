import {
  Resource,
  ResourceRef,
  Signal,
  computed,
  effect,
  resource,
  untracked,
} from "@angular/core";
import { describeError } from "../api.service";
import { CacheScope } from "../data-cache.service";

/**
 * A `resource` whose loader reads through a `CacheScope`, so the shared
 * freshness window, the de-duplication of concurrent reads for one path,
 * and the seeding a mutation does with `put` all still apply.
 *
 * `path` returning undefined leaves the resource idle, which is how a store
 * says "nobody is signed in" or "no article is selected". Changing the path
 * blanks the value and shows a loading state, which is right when the
 * subject itself changed. An invalidation instead reloads, which keeps the
 * last value on screen while a fresh one is fetched — the stale-while-
 * revalidate behaviour the pages were written against.
 *
 * The loader deliberately ignores its `abortSignal`. Two stores can await
 * the same in-flight read, so aborting one would fail the other; a load the
 * resource has superseded has its answer discarded either way.
 */
export function cachedResource<T>(
  scope: CacheScope,
  path: () => string | undefined,
  defaultValue: T,
): ResourceRef<T> {
  const ref = resource<T, string | undefined>({
    params: path,
    defaultValue,
    loader: ({ params }) => scope.get<T>(params),
  });
  effect(() => {
    scope.version();
    // A no-op while idle or while a first load is in flight, which is what
    // the initial run of this effect always sees.
    untracked(() => ref.reload());
  });
  return ref;
}

/**
 * The loaded value, or the fallback when the read failed. Reading `value()`
 * on a failed resource throws, so pages never touch it directly.
 */
export function valueOr<T>(ref: Resource<T>, fallback: T): Signal<T> {
  return computed(() => (ref.hasValue() ? ref.value() : fallback));
}

/** True once every resource has a value from the server, or one set locally. */
export function settled(...refs: Resource<unknown>[]): Signal<boolean> {
  return computed(() =>
    refs.every(
      (ref) => ref.status() === "resolved" || ref.status() === "local",
    ),
  );
}

/**
 * True only while a first value is being fetched. A refresh behind an
 * already-painted value is not loading, so an invalidation does not flash
 * the page back to its skeleton.
 */
export function firstLoad(...refs: Resource<unknown>[]): Signal<boolean> {
  return computed(() => refs.some((ref) => ref.status() === "loading"));
}

/** The first failure among the resources, as a sentence for the page. */
export function errorText(...refs: Resource<unknown>[]): Signal<string | null> {
  return computed(() => {
    const failed = refs.map((ref) => ref.error()).find((error) => !!error);
    return failed ? describeError(failed) : null;
  });
}
