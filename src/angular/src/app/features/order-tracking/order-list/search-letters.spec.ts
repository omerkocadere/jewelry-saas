import { describe, expect, it } from 'vitest';
import { letterCount, MIN_LETTERS } from './search-letters';

describe('letterCount — the letters "Harflerle" would look for', () => {
  // The server's reading (`OrderSearchText.LettersOf`): every letter, marks and all, digits and the rest left out.
  it.each([
    ['mire', 4],
    ['E-İ M R', 4],
    ['ıI', 2],
    ['Ş', 1],
    ['a1', 1],
    ['12 - +', 0],
    ['', 0],
    [undefined, 0],
  ])('reads %j as %i letters', (term, count) => {
    expect(letterCount(term)).toBe(count);
  });

  // A letter beyond the Basic Multilingual Plane is not a letter there: the server would refuse the term.
  it('counts nothing beyond the plane', () => {
    expect(letterCount('𝐀𝐁')).toBe(0);
  });

  it('asks for two, as the server does', () => {
    expect(MIN_LETTERS).toBe(2);
  });
});
