import { describe, expect, it } from 'vitest';
import { deviationPercent, needsEntry } from './pure-gold-rate';

describe('pure gold rate', () => {
  it('is a display while the feed can answer', () => {
    expect(
      needsEntry({ gramRate: 7000, provider: 'Harem', lastKnown: 7000, lastKnownAsOf: null }),
    ).toBe(false);
  });

  it('becomes an input the moment the feed goes silent', () => {
    expect(
      needsEntry({ gramRate: null, provider: null, lastKnown: 7000, lastKnownAsOf: null }),
    ).toBe(true);
  });

  it('still asks when nothing was ever recorded', () => {
    expect(
      needsEntry({ gramRate: null, provider: null, lastKnown: null, lastKnownAsOf: null }),
    ).toBe(true);
  });

  it('measures how far a typed figure is from the last known one', () => {
    expect(deviationPercent(7000, 7350)).toBe(5);
    expect(deviationPercent(7000, 70000)).toBe(900);
  });

  // The warning fires above a threshold; there must be no such thing as dividing by zero here.
  it('has nothing to compare against when nothing is known', () => {
    expect(deviationPercent(null, 7000)).toBeNull();
    expect(deviationPercent(0, 7000)).toBeNull();
  });
});
