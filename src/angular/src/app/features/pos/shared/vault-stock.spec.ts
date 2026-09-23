import type { VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import type { DraftItem } from './sale-draft';
import { kindsInStock, vaultStock } from './vault-stock';

/**
 * What the counter may still hand out of a drawer — money and metal read off the one holdings list.
 */
describe('vault stock', () => {
  const lira: ValuableRef = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null };
  const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 7 };

  const held = (asset: ValuableRef, quantity: number): VaultHoldingDto => ({
    asset: { ...asset, assetKey: `${asset.kind}` },
    quantity,
    fineValue: null,
    fineMetal: 'Gold',
    floatsWithRate: asset.kind === 'Cash',
  });

  const drawer = (...holdings: VaultHoldingDto[]): VaultSummaryDto => ({
    id: 1,
    name: 'Çekmece 1',
    code: null,
    kind: 'Drawer',
    storeId: 1,
    storeName: 'Merkez',
    isActive: true,
    isStoreDefault: true,
    holdings,
    totalPureGold: 0,
    isTotalPureGoldComplete: true,
    totalPureSilver: 0,
    isTotalPureSilverComplete: true,
    rates: [],
    lastMovementAt: null,
  });

  const line = (asset: ValuableRef, quantity: number): DraftItem => ({
    productId: null,
    ...asset,
    quantity,
    basis: 'PerUnit',
    price: 0,
    description: null,
    label: '',
    labelPrice: null,
    productKind: null,
  });

  it('reads cash and metal off the same list, less what the basket has promised', () => {
    const vault = drawer(held(lira, 2000), held(ceyrek, 3));
    const stock = vaultStock(vault, [line(lira, 500), line(ceyrek, 2)]);

    expect(stock.quantityOf(lira)).toBe(1500);
    expect(stock.quantityOf(ceyrek)).toBe(1);
  });

  it('has nothing of a valuable the drawer does not hold, or with no drawer at all', () => {
    expect(vaultStock(drawer(held(lira, 2000)), []).quantityOf(ceyrek)).toBe(0);
    expect(vaultStock(null, []).quantityOf(lira)).toBe(0);
  });

  it('closes a kind only once the basket has promised all of it', () => {
    const vault = drawer(held(lira, 2000), held(ceyrek, 2));

    expect([...kindsInStock(vault, [])]).toEqual(['Cash', 'GoldCoin']);
    expect([...kindsInStock(vault, [line(ceyrek, 2)])]).toEqual(['Cash']);
    expect(kindsInStock(null, []).size).toBe(0);
  });
});
