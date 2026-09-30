import { describe, expect, it } from 'vitest';
import { logoShape } from './logo-shape';

/**
 * A board's header is a strip: the logo is drawn at the strip's height, and its width follows — up to
 * 40% of the screen. So the shape decides how big a logo reads, not its pixels.
 */
describe('logoShape', () => {
  it('takes a landscape logo, and a square one', () => {
    expect(logoShape(1200, 400)).toBe('fits');
    expect(logoShape(512, 512)).toBe('fits');
    expect(logoShape(1600, 200)).toBe('fits');
  });

  /** 512 × 5000 would be drawn a few pixels wide at the strip's height. */
  it('calls a logo taller than it is wide too tall', () => {
    expect(logoShape(512, 5000)).toBe('tall');
    expect(logoShape(400, 401)).toBe('tall');
  });

  /** Past eight to one the strip's width runs out first, and the whole logo shrinks to a line. */
  it('calls a logo more than eight times as wide as it is tall too thin', () => {
    expect(logoShape(2000, 200)).toBe('thin');
    expect(logoShape(1600, 200)).toBe('fits');
  });
});
