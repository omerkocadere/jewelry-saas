/** A piece is plated GOLD unless the tenant says otherwise (Ünal Bey) — the form starts there, and the box stays open. */
const DEFAULT_PLATING = 'GOLD';

/**
 * The plating a new piece starts with: GOLD, as the list it is picked from writes it — the web shop's values when it
 * sells the product in platings, else the tenant's own list. None when the list has no GOLD: the box takes only what it
 * offers.
 */
export function defaultPlating(offered: readonly string[], listed: readonly string[]): string {
  const choices = offered.length > 0 ? offered : listed;
  return choices.find((value) => value.trim().toUpperCase() === DEFAULT_PLATING) ?? '';
}
