/**
 * Returns true when a single filter value should be considered "active" (non-empty).
 * Used by TableState for the filter badge count.
 */
export function isFilterValueActive(val: unknown): boolean {
  if (Array.isArray(val)) return val.length > 0;
  if (val === null || val === undefined) return false;
  if (typeof val === 'string') return val.length > 0;
  return true;
}
