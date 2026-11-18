import type { VaultOptionDto } from '@core/api/models';

/**
 * How a drawer is named in a picker: `Ön Kasa (A1)`, or just `Ön Kasa` when it carries no code.
 *
 * <p>One recipe, because four pickers across three features spelled it out and a tenant that starts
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

/** As much of a drawer as naming it among its fellows takes. */
interface StoredVault {
  readonly name: string;
  readonly storeId: number | null;
  readonly storeName: string | null;
}

/**
 * How each of `vaults` is named in a picker that may span branches: by its own name, with the
 * store beside it — `Ön Kasa · Merkez` — once the drawers on offer belong to more than one.
 *
 * <p>An admin looking across two branches has to see which one a sale will be rung up in, or which
 * one goods will land in, before it is; a tenant with one branch has nothing to tell apart and is
 * shown bare names. The till and the purchase dialog each decided that for themselves.</p>
 *
 * <p>Returns the namer rather than the names, because the two pickers build different options
 * around the same label.</p>
 */
export function storeQualifiedName(vaults: readonly StoredVault[]): (vault: StoredVault) => string {
  const acrossStores = new Set(vaults.map((vault) => vault.storeId)).size > 1;

  return (vault) =>
    acrossStores && vault.storeName ? `${vault.name} · ${vault.storeName}` : vault.name;
}
