import { describe, expect, it } from 'vitest';
import { deltaBadge, toneOf } from './summary-card';

/** The verdict a change badge paints its tile with — `DASHBOARD-THRESHOLDS.md` #15. */
describe('toneOf', () => {
  it('gives no verdict inside the 5% band, either way', () => {
    expect([5, -5, 0].map((shown) => toneOf(shown, false))).toEqual(['flat', 'flat', 'flat']);
  });

  it('calls a finished reading good or bad past the band', () => {
    expect(toneOf(6, false)).toBe('up');
    expect(toneOf(-6, false)).toBe('down');
  });

  it('never calls a running period bad — eleven in the morning is not a short day', () => {
    expect(toneOf(-70, true)).toBe('flat');
  });

  it('still calls a running period good once it has beaten a whole normal one', () => {
    expect(toneOf(12, true)).toBe('up');
  });
});

describe('deltaBadge', () => {
  it('carries whether its period is still running', () => {
    expect(deltaBadge(-40, 'normal temponuza göre', { running: true })).toEqual({
      value: -40,
      label: 'normal temponuza göre',
      kind: 'delta',
      running: true,
    });
    expect(deltaBadge(-40, 'önceki 30 güne göre')?.running).toBe(false);
  });

  it('draws no badge where there is nothing to compare against', () => {
    expect(deltaBadge(null, 'normal temponuza göre', { running: true })).toBeUndefined();
  });
});
