import { describe, expect, it } from 'vitest';
import { sseBackoff } from './sse.utils';

describe('sseBackoff', () => {
  it('waits five seconds, then doubles each wait up to thirty', () => {
    const backoff = sseBackoff();

    expect(Array.from({ length: 6 }, () => backoff.next())).toEqual([
      5_000, 10_000, 20_000, 30_000, 30_000, 30_000,
    ]);
  });

  /** An opened stream is the line being back: the next failure is a first one again. */
  it('starts over at five seconds once reset', () => {
    const backoff = sseBackoff();
    backoff.next();
    backoff.next();

    backoff.reset();

    expect(backoff.next()).toBe(5_000);
  });
});
