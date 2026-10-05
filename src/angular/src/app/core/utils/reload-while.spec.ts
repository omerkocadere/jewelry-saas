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
 * The refresh a status on screen gets while there is one to keep fresh — the price-screen list's
 * "online" badges. What matters is when it asks: on the interval while active, and never otherwise.
 */
describe('reloadWhile', () => {
  const EVERY = 1000;

  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function start() {
    const active = signal(false);
    const resource = { reload: vi.fn() };

    runInInjectionContext(TestBed.inject(EnvironmentInjector), () =>
      reloadWhile(active, resource, EVERY),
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
});
