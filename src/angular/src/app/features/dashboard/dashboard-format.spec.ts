import type { LookupData } from '@core/data/lookup-data';
import type { TranslateFn } from '@core/i18n';
import { dimensionLabel, valuableLabel } from './dashboard-format';

/** Echoes the key, so a label says which translation it asked for. */
const t = ((key: string) => key) as TranslateFn;

/** A lookup that knows one category. */
const lookup = {
  getCategoryById: (id: number) => (id === 4 ? { id: 4, name: 'Kolye' } : undefined),
} as unknown as LookupData;

describe('valuableLabel', () => {
  it('names a coin by its own name', () => {
    expect(valuableLabel(t, 'GoldCoin', 'CEYREK')).toBe('goldCoin.CEYREK');
  });

  it('names anything weighed by its kind', () => {
    expect(valuableLabel(t, 'GoldBar', '')).toBe('sale.tenderKind.GoldBar');
    expect(valuableLabel(t, 'ScrapGold', null)).toBe('sale.tenderKind.ScrapGold');
  });

  it('falls back to the kind for a coin the catalog did not name', () => {
    expect(valuableLabel(t, 'GoldCoin', '')).toBe('sale.tenderKind.GoldCoin');
  });
});

describe('dimensionLabel', () => {
  it('names a category row from the lookup, and a valuable row as the valuable it is', () => {
    expect(dimensionLabel(t, lookup, 'category', { id: 4, label: 'KLY' })).toBe('Kolye');

    // A çeyrek has no category: its row carries the coin's code and no id.
    expect(
      dimensionLabel(t, lookup, 'category', { id: null, label: 'CEYREK', valuable: 'GoldCoin' }),
    ).toBe('goldCoin.CEYREK');
    expect(
      dimensionLabel(t, lookup, 'category', { id: null, label: '', valuable: 'SilverBar' }),
    ).toBe('sale.tenderKind.SilverBar');
  });

  it('falls back to the code the server sent until the categories have loaded', () => {
    expect(dimensionLabel(t, lookup, 'category', { id: 9, label: 'BLZ' })).toBe('BLZ');
  });
});
