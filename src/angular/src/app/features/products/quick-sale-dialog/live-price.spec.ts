import { describe, expect, it } from 'vitest';
import { holdsSuggestion, reaskOutcome } from './live-price';

describe('holdsSuggestion', () => {
  it.each([
    // The box still shows what the dialog filled in.
    [21_240.02, 21_240.02, true],
    // Typed by the seller: there was never a suggestion, or the figure moved off it.
    [21_000, null, false],
    [21_000, 21_240.02, false],
    [null, 21_240.02, false],
    [null, null, false],
  ])('box %s against suggestion %s is %s', (box, suggested, held) => {
    expect(holdsSuggestion(box, suggested)).toBe(held);
  });
});

describe('reaskOutcome', () => {
  it('keeps the box when the suggestion did not move', () => {
    expect(reaskOutcome(21_240.02, 21_240.02)).toEqual({ kind: 'same' });
  });

  it('writes the new figure when it moved', () => {
    expect(reaskOutcome(21_240.02, 21_300)).toEqual({ kind: 'moved', box: 21_300 });
  });

  it('empties the box when the piece cannot be priced — a stale suggestion must not be sellable', () => {
    expect(reaskOutcome(21_240.02, null)).toEqual({ kind: 'unpriced' });
  });
});
