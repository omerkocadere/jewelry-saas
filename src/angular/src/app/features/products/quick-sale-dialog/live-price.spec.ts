import { describe, expect, it } from 'vitest';
import { holdsSuggestion, lossAnswer, reaskOutcome } from './live-price';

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

describe('lossAnswer', () => {
  it('sends the acceptance on the lock the loss was asked on', () => {
    expect(lossAnswer(true, 'lock-1', 'lock-1')).toEqual({ kind: 'accepted', sealOn: 'lock-1' });
  });

  it.each([
    // The lock ran out while the question stood — on this device's count or by the server's word —
    // or a new one is on its way.
    ['lock-1', null],
    // Another lock has taken its place.
    ['lock-1', 'lock-2'],
  ])('asks again when the loss was asked on %s and the live lock is %s', (askedOn, live) => {
    expect(lossAnswer(true, askedOn, live)).toEqual({ kind: 'askAgain' });
  });

  it.each([
    // "Nakit Sat" with nothing asked: the first send of every sale.
    [false, null, 'lock-1'],
    [false, null, null],
    // A plain press is never an acceptance, whatever question is open.
    [false, 'lock-1', 'lock-1'],
    // An acceptance with no question behind it agrees to nothing — and no lock is not "the same lock".
    [true, null, 'lock-1'],
    [true, null, null],
  ])(
    'sends plainly when accepting is %s, the loss was asked on %s and the live lock is %s',
    (accepting, askedOn, live) => {
      expect(lossAnswer(accepting, askedOn, live)).toEqual({ kind: 'plain' });
    },
  );
});
