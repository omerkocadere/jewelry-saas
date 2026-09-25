import {
  EnvironmentInjector,
  runInInjectionContext,
  signal,
  type WritableSignal,
} from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { reloadWhile } from './reload-while';

/**
 * The refresh a price on screen gets while it stays open — the POS line dialogs' quote and the
 * counter trays' board. What matters is when it asks: on the interval while open, never while closed,
 * and on opening only when the caller says the answer on hand is old.
 */
describe('reloadWhile', () => {
  const EVERY = 1000;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function start(options: { immediate?: () => boolean } = {}) {
    const active = signal(false);
    const resource = { reload: vi.fn() };

    runInInjectionContext(TestBed.inject(EnvironmentInjector), () =>
      reloadWhile(active, resource, EVERY, options),
    );
    TestBed.tick();

    return { active, reload: resource.reload };
  }

  function open(active: WritableSignal<boolean>, on: boolean): void {
    active.set(on);
    TestBed.tick();
  }

  it('asks nothing while closed, and on every interval while open', () => {
    const { active, reload } = start();

    vi.advanceTimersByTime(EVERY * 3);
    expect(reload).not.toHaveBeenCalled();

    open(active, true);
    expect(reload).not.toHaveBeenCalled();

    vi.advanceTimersByTime(EVERY * 2);
    expect(reload).toHaveBeenCalledTimes(2);

    open(active, false);
    vi.advanceTimersByTime(EVERY * 3);
    expect(reload).toHaveBeenCalledTimes(2);
  });

  it('asks at once on opening only when the caller says the answer is old', () => {
    let stale = false;
    const { active, reload } = start({ immediate: () => stale });

    open(active, true);
    expect(reload).not.toHaveBeenCalled();

    open(active, false);
    stale = true;
    open(active, true);
    expect(reload).toHaveBeenCalledTimes(1);
  });
});
