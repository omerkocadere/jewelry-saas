import {
  Component,
  createEnvironmentInjector,
  DestroyRef,
  EnvironmentInjector,
  inject,
  signal,
} from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { providePrimeNG } from 'primeng/config';
import { TableModule } from 'primeng/table';
import { TableStateDirective } from './table-state.directive';
import { sameRequest, stripEmpty, TableState } from './table.state';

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
 * The filter panel tells the state which element holds the filter boxes. What was typed there waits
 * out the debounce — a request a letter would be wasteful — and a pick is asked at once.
 */
describe('TableState.watchTyping', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [TableState] });
  });

  afterEach(() => vi.useRealTimers());

  async function connect() {
    const table = TestBed.inject(TableState<Row>);
    const filters = signal({ search: '', status: null as string | null });
    const host = document.createElement('div');
    const box = host.appendChild(document.createElement('input'));
    // The panel's own lifetime, apart from the state's — as a filter panel inside an `@if` has.
    const panel = createEnvironmentInjector([], TestBed.inject(EnvironmentInjector));
    table.watchTyping(host, panel.get(DestroyRef));
    table.connectSource({
      criteria: filters,
      params: (f, page) => ({ ...page, ...f }),
      fetch: () => of(NO_ROWS),
    });
    await vi.advanceTimersByTimeAsync(600);
    TestBed.tick();
    return { table, filters, box, panel };
  }

  const typeInto = (box: HTMLElement) =>
    box.dispatchEvent(new InputEvent('input', { bubbles: true }));

  async function after(ms: number) {
    await vi.advanceTimersByTimeAsync(ms);
    TestBed.tick();
  }

  it('waits out the debounce for a keystroke', async () => {
    const { table, filters, box } = await connect();

    typeInto(box);
    filters.set({ search: 'ba', status: null });
    await after(100);
    expect(table.appliedCriteria()).toEqual({});

    await after(500);
    expect(table.appliedCriteria()).toEqual({ search: 'ba' });
  });

  it('asks a pick at once', async () => {
    const { table, filters } = await connect();

    filters.set({ search: '', status: 'READY' });
    await after(0);

    expect(table.appliedCriteria()).toEqual({ status: 'READY' });
  });

  it('does not let a pick inherit the keystroke before it', async () => {
    const { table, filters, box } = await connect();

    typeInto(box);
    filters.set({ search: 'ba', status: null });
    await after(600);
    filters.set({ search: 'ba', status: 'READY' });
    await after(0);

    expect(table.appliedCriteria()).toEqual({ search: 'ba', status: 'READY' });
  });

  it('waits out a keystroke in a number box, which writes its value with no input event', async () => {
    const { table, filters, box } = await connect();

    box.dispatchEvent(new KeyboardEvent('keydown', { key: '5', bubbles: true }));
    filters.set({ search: '', status: '5' });
    await after(100);
    expect(table.appliedCriteria()).toEqual({});

    await after(500);
    expect(table.appliedCriteria()).toEqual({ status: '5' });
  });

  it('does not hold up a later pick for a keystroke that changed nothing', async () => {
    const { table, filters, box } = await connect();

    // Backspace in an empty box: a key that edits, and no change follows it.
    box.dispatchEvent(new KeyboardEvent('keydown', { key: 'Backspace', bubbles: true }));
    await after(2000);
    filters.set({ search: '', status: 'READY' });
    await after(0);

    expect(table.appliedCriteria()).toEqual({ status: 'READY' });
  });

  it('stops listening when the panel goes, though the state stays', async () => {
    const { table, filters, box, panel } = await connect();

    panel.destroy();
    typeInto(box);
    filters.set({ search: 'ba', status: null });
    await after(0);

    expect(table.appliedCriteria()).toEqual({ search: 'ba' });
  });

  it('takes a switch as a pick: its input event is a plain Event, not an edit', async () => {
    const { table, filters, box } = await connect();

    box.dispatchEvent(new Event('input', { bubbles: true }));
    filters.set({ search: '', status: 'READY' });
    await after(0);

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

/**
 * Selection is of the rows the screen shows: the page where it pages, everything loaded so far where it
 * scrolls. A card ticked on the first screenful must still be there to untick once a second has been
 * read — `setSelection` and `pageSelection` once looked at the last page alone, so it could not be.
 */
describe('TableState selection', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [TableState] });
  });

  afterEach(() => vi.useRealTimers());

  const PAGES: Record<number, Row[]> = { 1: [{ id: 1 }, { id: 2 }], 2: [{ id: 3 }, { id: 4 }] };

  async function onSecondPage(infiniteScroll: boolean) {
    const table = TestBed.inject(TableState<Row>);
    if (infiniteScroll) table.withInfiniteScroll();
    table.withPageSize(2).withSelection();
    table.connectSource({
      params: (_, page) => page,
      fetch: ({ PageNumber }) =>
        of({
          ...NO_ROWS,
          pageNumber: PageNumber ?? 1,
          items: PAGES[PageNumber ?? 1],
          totalCount: 4,
          hasNextPage: (PageNumber ?? 1) === 1,
        }),
    });
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
    table.setSelection([{ id: 1 }]);

    table.loadMore();
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
    return table;
  }

  it('sees a row picked on an earlier screenful of a scrolling list', async () => {
    const table = await onSecondPage(true);

    expect(table.pageSelection().map((row) => row.id)).toEqual([1]);
  });

  it('lets a row of an earlier screenful be unpicked', async () => {
    const table = await onSecondPage(true);

    table.setSelection([]);

    expect([...table.selectedIds()]).toEqual([]);
  });

  it('picks and unpicks among everything loaded, leaving no one else out', async () => {
    const table = await onSecondPage(true);

    table.setSelection([{ id: 1 }, { id: 4 }]);
    expect([...table.selectedIds()].sort()).toEqual([1, 4]);

    table.setSelection([{ id: 4 }]);
    expect([...table.selectedIds()]).toEqual([4]);
  });

  it('keeps a row of another page when a paginated page is changed', async () => {
    const table = await onSecondPage(false);

    // The second page is the view; the first page's pick is not on it, but is not lost.
    expect(table.pageSelection()).toEqual([]);
    table.setSelection([{ id: 3 }]);

    expect([...table.selectedIds()].sort()).toEqual([1, 3]);
  });
});

describe('a text filter, as every list sends it', () => {
  it('goes out trimmed, and as nothing when it is only spaces', () => {
    expect(stripEmpty({ search: '  nkc ', city: '', note: '   ', page: 0 })).toEqual({
      search: 'nkc',
      city: undefined,
      note: undefined,
      page: 0,
    });
  });

  it('asks nothing new for a space typed after the word', () => {
    expect(sameRequest({ search: 'nkc' }, { search: 'nkc ' })).toBe(true);
    expect(sameRequest({ search: '' }, { search: '  ' })).toBe(true);
    expect(sameRequest({ search: 'nkc' }, { search: 'nk' })).toBe(false);
  });
});

/**
 * A count or a date reads highest-first: the first click on such a column sorts it descending, and the header's arrow
 * says so — PrimeNG starts every column ascending, and the arrow must never point one way while the rows run the other.
 * A text column keeps ascending first.
 */
describe('TableState descendingFirst', () => {
  @Component({
    imports: [TableModule, TableStateDirective],
    providers: [TableState],
    template: `
      <p-table
        [appTableState]="table"
        data-no-viewport-fit="a test host, not a page"
        [value]="table.items()"
        [lazy]="true"
        [totalRecords]="table.totalCount()"
        (onSort)="table.onSort($event)"
      >
        <ng-template #header>
          <tr>
            <th pSortableColumn="name">Ad <p-sorticon field="name" /></th>
            <th pSortableColumn="orderCount">Sipariş <p-sorticon field="orderCount" /></th>
          </tr>
        </ng-template>
        <ng-template #body let-row>
          <tr>
            <td>{{ row.id }}</td>
          </tr>
        </ng-template>
      </p-table>
    `,
  })
  class Host {
    readonly table = inject(TableState<Row>);
    readonly asked: (string | undefined)[] = [];

    constructor() {
      this.table.connectSource({
        descendingFirst: ['orderCount'],
        params: (_, page) => page,
        fetch: (params) => {
          this.asked.push(params.OrderBy);
          return of(NO_ROWS);
        },
      });
    }
  }

  async function render() {
    TestBed.configureTestingModule({ providers: [providePrimeNG({})] });
    const fixture = TestBed.createComponent(Host);
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await settle();
    const host = fixture.nativeElement as HTMLElement;
    const header = (field: string) =>
      host.querySelector<HTMLElement>(
        `th[psortablecolumn="${field}"], th[pSortableColumn="${field}"]`,
      )!;
    const click = async (field: string) => {
      header(field).click();
      await settle();
    };
    /** The order the last request asked, and what the column's header announces. */
    const state = (field: string) => ({
      asked: fixture.componentInstance.asked.at(-1),
      ariaSort: header(field).getAttribute('aria-sort'),
    });
    return { click, state, asked: () => fixture.componentInstance.asked };
  }

  it('sorts a count highest-first on the first click, its arrow agreeing, and lowest-first on the second', async () => {
    const { click, state, asked } = await render();

    await click('orderCount');
    expect(state('orderCount')).toEqual({ asked: 'orderCount desc', ariaSort: 'descending' });
    // Turned before it was asked: no lowest-first request went out on the way.
    expect(asked()).toEqual([undefined, 'orderCount desc']);

    await click('orderCount');
    expect(state('orderCount')).toEqual({ asked: 'orderCount asc', ariaSort: 'ascending' });
  });

  it('keeps a text column ascending first, and starts the count over highest-first after it', async () => {
    const { click, state } = await render();

    await click('name');
    expect(state('name')).toEqual({ asked: 'name asc', ariaSort: 'ascending' });

    await click('orderCount');
    expect(state('orderCount')).toEqual({ asked: 'orderCount desc', ariaSort: 'descending' });
  });
});
