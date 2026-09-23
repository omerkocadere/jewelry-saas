import { describe, expect, it } from 'vitest';
import { defaultDrawerId } from './default-drawer';

describe('defaultDrawerId', () => {
  const drawer = (id: number, isStoreDefault = false) => ({ id, isStoreDefault });

  it('starts on the store’s kasa, wherever it sorts', () => {
    expect(defaultDrawerId([drawer(1), drawer(2, true), drawer(3)])).toBe(2);
  });

  it('starts on the only drawer there is, kasa or not', () => {
    expect(defaultDrawerId([drawer(4)])).toBe(4);
  });

  it('leaves the choice to an admin looking across two stores', () => {
    // Two kasas means two branches; picking the first would ring the sale up in the wrong one.
    expect(defaultDrawerId([drawer(1, true), drawer(2, true)])).toBeNull();
  });

  it('leaves the choice open when several drawers stand and none is the kasa', () => {
    expect(defaultDrawerId([drawer(1), drawer(2)])).toBeNull();
  });

  it('has nothing to start on while no drawer has loaded', () => {
    expect(defaultDrawerId([])).toBeNull();
  });

  it('starts an admin across two stores on the drawer they last sold from', () => {
    expect(defaultDrawerId([drawer(1, true), drawer(2, true), drawer(3)], 2)).toBe(2);
  });

  it('never lets the memory override a store’s kasa or a lone drawer', () => {
    // A seller's kasa is where their counter is; what they picked once for an odd sale is not.
    expect(defaultDrawerId([drawer(1), drawer(2, true)], 1)).toBe(2);
    expect(defaultDrawerId([drawer(4)], 9)).toBe(4);
  });

  it('forgets a remembered drawer that is no longer offered', () => {
    // Closed, or access lost — starting on it would be a drawer the counter cannot post to.
    expect(defaultDrawerId([drawer(1, true), drawer(2, true)], 7)).toBeNull();
  });
});
