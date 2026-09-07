/**
 * Lets the newest of several overlapping async calls win. Each `begin()`
 * supersedes the ones before it and returns a predicate that says whether
 * that call is still the latest, so a late response can be dropped instead
 * of overwriting newer state.
 *
 *   const current = this.latest.begin();
 *   const value = await fetch();
 *   if (!current()) return;
 */
export class Latest {
  private generation = 0;

  begin(): () => boolean {
    const generation = ++this.generation;
    return () => generation === this.generation;
  }

  /** Supersede whatever is in flight without starting anything new. */
  reset(): void {
    this.generation += 1;
  }
}
