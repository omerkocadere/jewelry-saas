import { computed, type Signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { tr } from 'date-fns/locale';
import { formatRelativeTime, injectMinuteTick } from './relative-time';

/**
 * These pin the two things that were actually wrong, not the formatting itself (that is date-fns'):
 *
 *  - the label has to keep counting while its input stands still, which is why `injectMinuteTick`
 *    exists — a pure pipe sat here before and froze at whatever the first render said;
 *  - only an *unparseable* value degrades to `''`. A blanket try/catch also swallowed a bad locale
 *    and a date-fns contract change, blanking every row in the feed with nothing in the console.
 */
describe('formatRelativeTime', () => {
  const iso = (msAgo: number) => new Date(Date.now() - msAgo).toISOString();

  it('renders elapsed time in the given locale', () => {
    expect(formatRelativeTime(iso(5 * 60_000), tr)).toBe('5 dakika önce');
  });

  it.each([
    ['null', null],
    ['undefined', undefined],
    ['empty', ''],
    ['unparseable', 'not-a-date'],
  ])('returns an empty string for %s', (_label, value) => {
    expect(formatRelativeTime(value, tr)).toBe('');
  });

  it('does not swallow a broken locale — that would blank every row silently', () => {
    // A `Locale` whose distance table is missing is a wiring bug, not user data. It must surface.
    const broken = { ...tr, formatDistance: undefined } as unknown as typeof tr;

    expect(() => formatRelativeTime(iso(60_000), broken)).toThrow();
  });
});

describe('injectMinuteTick', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it('changes on the very first minute, not just from the second', () => {
    let tick!: Signal<number>;
    TestBed.runInInjectionContext(() => {
      tick = injectMinuteTick();
    });

    // Seeded at 0 and counting from 1. Emitting `interval`'s own 0 here would be `Object.is`-equal
    // to the seed, so the first minute would pass with no change and the label would sit stale for
    // two minutes instead of one.
    expect(tick()).toBe(0);
    vi.advanceTimersByTime(60_000);
    expect(tick()).toBe(1);
  });

  it('drives a label built the way the bell and the QR feed build theirs', () => {
    let tick!: Signal<number>;
    TestBed.runInInjectionContext(() => {
      tick = injectMinuteTick();
    });

    let builds = 0;
    const label = computed(() => {
      tick();
      return ++builds;
    });

    expect(label()).toBe(1);
    expect(label()).toBe(1); // memoised within the minute — not recomputed per change detection

    vi.advanceTimersByTime(60_000);
    expect(label()).toBe(2);

    vi.advanceTimersByTime(60_000);
    expect(label()).toBe(3);
  });

  it('stops when its injection context is destroyed', () => {
    let tick!: Signal<number>;
    TestBed.runInInjectionContext(() => {
      tick = injectMinuteTick();
    });

    vi.advanceTimersByTime(60_000);
    expect(tick()).toBe(1);

    TestBed.resetTestingModule();
    vi.advanceTimersByTime(5 * 60_000);

    // Unsubscribed on destroy: closing the popover must not leave a timer running for the session.
    expect(tick()).toBe(1);
  });
});
