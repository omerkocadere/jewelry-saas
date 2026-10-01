import { Component, inject, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TableState } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, Subject } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { FilterPanel } from './filter-panel';

interface Row {
  id: number;
}

const page = (totalCount: number) => ({
  pageNumber: 1,
  pageSize: 10,
  totalPages: 1,
  totalCount,
  hasPreviousPage: false,
  hasNextPage: false,
  items: [] as Row[],
});

@Component({
  imports: [FilterPanel],
  providers: [TableState],
  template: `
    <app-filter-panel
      [(collapsed)]="collapsed"
      [summary]="summary()"
      (refreshed)="refreshes.set(refreshes() + 1)"
    >
      <input filterBar aria-label="search" />
      <span class="more-filters">more filters</span>
    </app-filter-panel>
  `,
})
class Host {
  readonly collapsed = signal(true);
  readonly summary = signal<string | undefined>(undefined);
  readonly refreshes = signal(0);
  readonly table = inject(TableState<Row>);
  readonly answers = new Subject<ReturnType<typeof page>>();
  fetches = 0;

  constructor() {
    this.table.connectSource({
      criteria: signal({ search: '' }),
      params: (f, p) => ({ ...p, ...f }),
      fetch: () => {
        this.fetches++;
        return this.fetches === 1 ? of(page(61)) : this.answers;
      },
    });
  }
}

/**
 * The bar is what stays in reach while the panel is folded — a search box, the quick filters. It must
 * not fold the panel when tapped, and the refresh it sits beside must reach whatever else the screen
 * keeps beside its table.
 */
describe('FilterPanel', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({
      imports: [Host],
      providers: [providePrimeNG({}), provideTranslocoTesting()],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function render() {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const header = () => el.querySelector('.p-panel-header') as HTMLElement;
    return { fixture, el, header, host: fixture.componentInstance };
  }

  it('keeps the bar in the header, in reach while the panel is folded', async () => {
    const { header, host } = await render();

    expect(host.collapsed()).toBe(true);
    expect(header().querySelector('[aria-label="search"]')).not.toBeNull();
    expect(header().querySelector('.more-filters')).toBeNull();
  });

  it('does not fold or unfold when the bar is tapped', async () => {
    const { fixture, el, host } = await render();

    (el.querySelector('[aria-label="search"]') as HTMLElement).click();
    fixture.detectChanges();

    expect(host.collapsed()).toBe(true);
  });

  it('unfolds from its title, and the screen hears it', async () => {
    const { fixture, el, host } = await render();

    (el.querySelector('.p-panel-title') as HTMLElement).click();
    fixture.detectChanges();

    expect(host.collapsed()).toBe(false);
  });

  it('can be unfolded by the screen', async () => {
    const { fixture, el, host } = await render();

    host.collapsed.set(false);
    fixture.detectChanges();

    expect(el.querySelector('.p-panel-content-container .more-filters')).not.toBeNull();
    expect(el.querySelector('p-panel')?.getAttribute('data-p')).not.toContain('collapsed');
  });

  it('refreshes the table, then tells the screen', async () => {
    const { fixture, el, host } = await render();

    (el.querySelector('[aria-label="common.refresh"]') as HTMLElement).click();
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);

    expect(host.fetches).toBe(2);
    expect(host.refreshes()).toBe(1);
  });

  /** A choice that moved inside the folded panel — the ikas list's period on a phone — still reads beside the count. */
  it('says beside the count what the screen names, and nothing when it names nothing', async () => {
    const { fixture, header, host } = await render();
    expect(header().textContent).not.toContain('·');

    host.summary.set('Son 3 gün');
    fixture.detectChanges();

    expect(header().textContent).toContain('61');
    expect(header().textContent).toContain('Son 3 gün');
  });

  it('keeps the count while a request is out, and says one is', async () => {
    const { fixture, header, host } = await render();

    expect(header().textContent).toContain('61');
    expect(header().querySelector('.pi-spinner')).toBeNull();

    host.table.reload();
    fixture.detectChanges();
    await vi.advanceTimersByTimeAsync(0);
    fixture.detectChanges();

    expect(header().textContent).toContain('61');
    expect(header().querySelector('.pi-spinner')).not.toBeNull();
  });
});
