import { describe, expect, it } from 'vitest';
import { fitHeight } from './viewport-fit.directive';

describe('fitHeight', () => {
  it('gives the table what the screen has left under its top, once what follows it is paid for', () => {
    // 856px screen, table starts 213px down, paginator + card + page padding take 82px.
    expect(fitHeight(856, 213, 82, 320)).toBe(561);
  });

  it('gives a table that starts lower less: a taller filter panel moves its top down', () => {
    expect(fitHeight(856, 300, 82, 320)).toBe(474);
  });

  it('never goes under the floor, so a short window scrolls the page rather than showing one row', () => {
    expect(fitHeight(400, 213, 82, 320)).toBe(320);
    expect(fitHeight(560, 269, 82, 224)).toBe(224);
  });

  it('rounds a fractional measure down, so zoom cannot add a scrollbar of its own', () => {
    expect(fitHeight(855.9, 212.4, 81.6, 320)).toBe(561);
  });
});
