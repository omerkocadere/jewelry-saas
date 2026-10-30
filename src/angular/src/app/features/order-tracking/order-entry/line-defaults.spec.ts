import { describe, expect, it } from 'vitest';
import { defaultPlating } from './line-defaults';

describe('defaultPlating', () => {
  it('starts a piece the web shop sells in platings on its GOLD, written its way', () => {
    expect(
      defaultPlating(['925 ayar gümüş kaplama', 'Gold', '14 ayar altın kaplama'], ['GOLD', '22 K']),
    ).toBe('Gold');
  });

  it('leaves the plating empty when the product is not sold in GOLD — never a value it does not offer', () => {
    expect(defaultPlating(['925 ayar gümüş kaplama'], ['GOLD'])).toBe('');
  });

  it('picks GOLD from the tenant’s own list for a piece the web shop sells in no plating', () => {
    expect(defaultPlating([], ['22 K', 'GOLD', 'BEYAZ RODYUM RODAJ'])).toBe('GOLD');
  });

  it('leaves it empty when the tenant’s list has no GOLD — the box takes only what the list holds', () => {
    expect(defaultPlating([], ['22 K'])).toBe('');
  });
});
