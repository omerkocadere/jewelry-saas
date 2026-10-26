import { describe, expect, it } from 'vitest';
import { editedOrderedAtOf, orderedAtOf } from './ordered-at';

const now = new Date(2026, 9, 25, 14, 32, 10);

describe('orderedAtOf', () => {
  it('sends nothing for today: the server stamps the moment it is saved', () => {
    expect(orderedAtOf(new Date(2026, 9, 25), now)).toBeNull();
    expect(orderedAtOf(null, now)).toBeNull();
  });

  it('puts an earlier day typed from the chat at the clock of the save', () => {
    expect(orderedAtOf(new Date(2026, 9, 23), now)).toBe(
      new Date(2026, 9, 23, 14, 32, 10).toISOString(),
    );
  });
});

describe('editedOrderedAtOf', () => {
  const held = new Date(2026, 9, 24, 16, 5, 0).toISOString();

  it('sends nothing while the day is the order’s own: the order keeps its moment', () => {
    expect(editedOrderedAtOf(new Date(2026, 9, 24), held)).toBeNull();
    expect(editedOrderedAtOf(null, held)).toBeNull();
  });

  it('moves the order to the day picked at the clock it was placed at', () => {
    expect(editedOrderedAtOf(new Date(2026, 9, 20), held)).toBe(
      new Date(2026, 9, 20, 16, 5, 0).toISOString(),
    );
  });
});
