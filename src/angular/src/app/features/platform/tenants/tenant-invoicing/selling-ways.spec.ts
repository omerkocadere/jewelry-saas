import { describe, expect, it } from 'vitest';
import { sellingWays } from './selling-ways';

describe('sellingWays', () => {
  it.each([
    [
      { sellsAtCounter: true, sellsOnline: false },
      { counter: true, online: false },
    ],
    [
      { sellsAtCounter: false, sellsOnline: true },
      { counter: false, online: true },
    ],
    [
      { sellsAtCounter: true, sellsOnline: true },
      { counter: true, online: true },
    ],
  ])('asks only about the ways the plan sells by: %j', (plan, expected) => {
    expect(sellingWays(plan)).toEqual(expected);
  });

  it('asks about both when the plan names neither — the admin says which the account has', () => {
    expect(sellingWays({ sellsAtCounter: false, sellsOnline: false })).toEqual({
      counter: true,
      online: true,
    });
  });
});
