/**
 * Returns true when a single filter value should be considered "active" (non-empty). A text of
 * spaces only is no filter: nothing was typed to look for. Used by TableState for the filter badge
 * count and for what it sends.
 */
export function isFilterValueActive(val: unknown): boolean {
  if (Array.isArray(val)) return val.length > 0;
  if (val === null || val === undefined) return false;
  if (typeof val === 'string') return val.trim().length > 0;
  return true;
}
