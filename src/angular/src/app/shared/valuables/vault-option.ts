import type { VaultOptionDto } from '@core/api/models';

/**
 * How a drawer is named in a picker: `Ön Kasa (A1)`, or just `Ön Kasa` when it carries no code.
 *
 * <p>One recipe, because four pickers across three features spelled it out and a shop that starts
 * coding its drawers would have seen the code appear on some screens and not others — on screens the
 * same seller moves between mid-sale.</p>
 *
 * <p>Not every picker wants it: the sales summary lists drawers by bare name on purpose, because it
 * offers every drawer the caller can *ask about* rather than the ones they work, and a code there
 * reads as a drawer they can post to.</p>
 */
export function vaultOptionLabel(vault: VaultOptionDto): string {
  return vault.code ? `${vault.name} (${vault.code})` : vault.name;
}
