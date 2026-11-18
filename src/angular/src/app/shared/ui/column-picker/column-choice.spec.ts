import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, describe, expect, it } from 'vitest';
import { injectColumnChoice, type ColumnOption } from './column-choice';

const KEY = 'ks-test-cols';

function choose(options: ColumnOption[], renamed?: Record<string, string>) {
  const offered = signal(options);
  const choice = TestBed.runInInjectionContext(() =>
    injectColumnChoice({ storageKey: KEY, defaults: ['a', 'b'], options: offered, renamed }),
  );
  return { choice, offered };
}

const abc: ColumnOption[] = [
  { key: 'a', label: 'A' },
  { key: 'b', label: 'B' },
  { key: 'c', label: 'C' },
];

describe('injectColumnChoice', () => {
  afterEach(() => localStorage.clear());

  it('shows the defaults on a first visit, and keeps a choice for the next', () => {
    expect([...choose(abc).choice.shown()]).toEqual(['a', 'b']);

    choose(abc).choice.set(['c']);

    expect([...choose(abc).choice.shown()]).toEqual(['c']);
  });

  // A layout saved by someone offered more never draws a column this person is not offered.
  it('draws only what is offered, whatever was saved', () => {
    localStorage.setItem(KEY, JSON.stringify(['a', 'secret']));
    const { choice, offered } = choose(abc);

    expect([...choice.shown()]).toEqual(['a']);
    expect(choice.ticked()).toEqual(['a', 'secret']);

    offered.set([{ key: 'b', label: 'B' }]);
    expect([...choice.shown()]).toEqual([]);
  });

  it('falls back to the defaults for a saved value it cannot read, or an empty one', () => {
    localStorage.setItem(KEY, '{not json');
    expect([...choose(abc).choice.shown()]).toEqual(['a', 'b']);

    localStorage.setItem(KEY, '[]');
    expect([...choose(abc).choice.shown()]).toEqual(['a', 'b']);
  });

  it('carries a renamed column over to its new key', () => {
    localStorage.setItem(KEY, JSON.stringify(['old']));

    expect([...choose(abc, { old: 'c' }).choice.shown()]).toEqual(['c']);
  });
});
