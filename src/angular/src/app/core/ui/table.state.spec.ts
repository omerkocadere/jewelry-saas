import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { TableState } from './table.state';

interface Row {
  id: number;
}

const NO_ROWS = {
  pageNumber: 1,
  pageSize: 10,
  totalPages: 0,
  totalCount: 0,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [] as Row[],
};

/**
 * `appliedCriteria` is the question the last request asked — for whatever else on the screen must ask
 * the same one (the counts beside a period picker): debounced, with a too-short search held back.
 */
describe('TableState.appliedCriteria', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [TableState] });
  });

  afterEach(() => vi.useRealTimers());

  async function connect() {
    const table = TestBed.inject(TableState<Row>);
    const filters = signal({ search: '', status: null as string | null });
    table.connectSource({
      criteria: filters,
      minLength: 2,
      params: (f, page) => ({ ...page, ...f }),
      fetch: () => of(NO_ROWS),
    });
    await settle();
    return { table, filters };
  }

  async function settle() {
    await vi.advanceTimersByTimeAsync(600);
    TestBed.tick();
  }

  it('starts on the filters as they open, emptied keys dropped', async () => {
    const { table } = await connect();

    expect(table.appliedCriteria()).toEqual({});
  });

  it('follows the filters once the debounce settles, not keystroke by keystroke', async () => {
    const { table, filters } = await connect();

    filters.set({ search: 'ba', status: 'READY' });
    await vi.advanceTimersByTimeAsync(100);
    TestBed.tick();
    expect(table.appliedCriteria()).toEqual({});

    await settle();
    expect(table.appliedCriteria()).toEqual({ search: 'ba', status: 'READY' });
  });

  it('holds the last question while a search is still too short to ask', async () => {
    const { table, filters } = await connect();

    filters.set({ search: '', status: 'READY' });
    await settle();
    filters.set({ search: 'b', status: 'DELIVERED' });
    await settle();

    expect(table.appliedCriteria()).toEqual({ status: 'READY' });
  });
});

/**
 * `loadMoreError` is a failed `loadMore()`: rows already on screen, and the grid's footer offers the
 * retry. A paginated table's second page is not that — it is the whole view, and its failure is the
 * list's failure, for the screen's own error state to show.
 */
describe('TableState.loadMoreError', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [TableState] });
  });

  afterEach(() => vi.useRealTimers());

  async function onAFailedSecondPage(infiniteScroll: boolean) {
    const table = TestBed.inject(TableState<Row>);
    if (infiniteScroll) table.withInfiniteScroll();
    table.connectSource({
      params: (_, page) => page,
      fetch: ({ PageNumber }) =>
        PageNumber === 1
          ? of({ ...NO_ROWS, items: [{ id: 1 }], totalCount: 20, hasNextPage: true })
          : throwError(() => new Error('ikas is busy')),
    });
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();

    table.loadMore();
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
    return table;
  }

  it('is a scrolling grid whose next page failed', async () => {
    const table = await onAFailedSecondPage(true);

    expect(table.status()).toBe('error');
    expect(table.loadMoreError()).toBe(true);
  });

  it('is never a paginated page that failed — that is the list failing', async () => {
    const table = await onAFailedSecondPage(false);

    expect(table.status()).toBe('error');
    expect(table.loadMoreError()).toBe(false);
  });
});
