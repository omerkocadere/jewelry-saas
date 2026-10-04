import { describe, expect, it } from 'vitest';
import { labelOfPiece } from './label-of-piece';

describe('labelOfPiece', () => {
  it.each([
    [21_240.02, 21_240.02],
    [0.01, 0.01],
    // What the server answers when the lock holds no rate for the piece's metal: not a price.
    [0, null],
    [-1, null],
  ])('reads a server price of %d as a label of %s', (price, label) => {
    expect(labelOfPiece(price)).toBe(label);
  });
});
