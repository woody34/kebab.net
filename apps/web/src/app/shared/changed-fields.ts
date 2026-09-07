/**
 * The entries of `edited` that differ from what is stored, which is the body
 * of a merge patch. An empty result means the form already matches the record.
 *
 * Only the keys `edited` carries are considered: a key it leaves out is one
 * this form does not own, and a patch must not speak for those.
 */
export function changedFields<T extends object>(
  stored: Partial<T> | null | undefined,
  edited: T,
): Partial<T> {
  if (!stored) {
    return { ...edited };
  }

  const changes: Partial<T> = {};
  for (const key of Object.keys(edited) as (keyof T)[]) {
    if (!Object.is(stored[key] ?? null, edited[key] ?? null)) {
      changes[key] = edited[key];
    }
  }

  return changes;
}
