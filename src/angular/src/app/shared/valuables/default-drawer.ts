import type { VaultOptionDto } from '@core/api/models';

/**
 * The drawer a screen starts on: the store's own kasa, when the list holds exactly one.
 *
 * <p><b>Why the kasa.</b> Every store has one, everybody in the store works it, and it is where money
 * lands unless somebody says otherwise — so the counter can require a drawer without the seller ever
 * having to pick one. The till and the collection dialog both start here, and a seller moving between
 * them mid-sale finds the same drawer already chosen on both.</p>
 *
 * <p><b>Otherwise, only an answer with no alternative — or the one this person last chose.</b> A list
 * with a single drawer is that drawer, kasa or not. A list holding two kasas is an admin looking across
 * two branches: picking one for them would ring a sale up in whichever store sorts first, so it falls to
 * {@link remembered} — the drawer they last sold from on this device — and only when that is gone too
 * does the screen start empty and ask. Callers pass drawers only: a bank account is never somewhere a
 * counter starts.</p>
 *
 * <p>The memory never overrides a kasa or a lone drawer. A seller's store kasa is where their counter
 * is; what they picked yesterday for one odd sale is not.</p>
 */
export function defaultDrawerId(
  drawers: readonly Pick<VaultOptionDto, 'id' | 'isStoreDefault'>[],
  remembered: number | null = null,
): number | null {
  const kasas = drawers.filter((drawer) => drawer.isStoreDefault);

  if (kasas.length === 1) return kasas[0].id;
  if (drawers.length === 1) return drawers[0].id;

  return remembered !== null && drawers.some((drawer) => drawer.id === remembered)
    ? remembered
    : null;
}
