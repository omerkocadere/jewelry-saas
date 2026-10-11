import { describe, expect, it } from 'vitest';
import { deltaBadge } from './summary-card';

describe('deltaBadge', () => {
  it('is a percentage change, with what it was measured against', () => {
    expect(deltaBadge(-40, 'önceki 30 güne göre')).toEqual({
      value: -40,
      label: 'önceki 30 güne göre',
      kind: 'delta',
    });
  });

  it('draws no badge where there is nothing to compare against', () => {
    expect(deltaBadge(null, 'önceki 30 güne göre')).toBeUndefined();
  });
});
