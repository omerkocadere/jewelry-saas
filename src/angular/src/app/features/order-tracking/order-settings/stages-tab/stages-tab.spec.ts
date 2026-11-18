import type { Signal, WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ProductionStageDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { StagesTab } from './stages-tab';

const STAGES: ProductionStageDto[] = [
  { id: 1, name: '02/11 PUNTA', sortOrder: 0, color: 'Orange', isActive: true },
  { id: 2, name: 'Çilada', sortOrder: 1, color: 'Blue', isActive: true },
  { id: 3, name: '01/11 PUNTA', sortOrder: 2, color: 'Orange', isActive: false },
  { id: 4, name: 'İş bitti', sortOrder: 3, color: 'Green', isActive: false },
];

/** The tab's own state, which its template reads and a spec has to as well. */
interface Seams {
  rows: WritableSignal<ProductionStageDto[]>;
  view: WritableSignal<'active' | 'retired'>;
  search: WritableSignal<string>;
  shown: Signal<ProductionStageDto[]>;
  first: WritableSignal<number>;
  viewOptions: Signal<{ value: string; label: string }[]>;
  emptyMessage: Signal<string>;
}

function render(stages: ProductionStageDto[] = STAGES) {
  TestBed.configureTestingModule({
    imports: [StagesTab],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: {} },
      { provide: ConfirmDialogHelper, useValue: {} },
    ],
  });
  // What the tab draws is PrimeNG's business: its own state is what is under test.
  TestBed.overrideComponent(StagesTab, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(StagesTab);
  fixture.componentRef.setInput('stages', stages);
  fixture.detectChanges();
  return fixture.componentInstance as unknown as Seams;
}

const names = (tab: Seams) => tab.shown().map((stage) => stage.name);

describe('StagesTab — the two lists', () => {
  it('shows the stages in use first, in Turkish alphabetical order', () => {
    const tab = render();

    expect(names(tab)).toEqual(['02/11 PUNTA', 'Çilada']);
  });

  it('shows the stages turned off in the other list', () => {
    const tab = render();
    tab.view.set('retired');

    expect(names(tab)).toEqual(['01/11 PUNTA', 'İş bitti']);
  });

  it('counts each list on its own button', () => {
    const tab = render();

    expect(tab.viewOptions().map((option) => option.value)).toEqual(['active', 'retired']);
    expect(tab.viewOptions().map((option) => option.label)).toEqual([
      'orderTracking.stages.viewActive',
      'orderTracking.stages.viewRetired',
    ]);
  });

  // A stage turned off in the list in use is gone from it at once, and found in the other.
  it('moves a stage to the other list when it is turned off', () => {
    const tab = render();
    tab.rows.update((rows) =>
      rows.map((stage) => (stage.id === 2 ? { ...stage, isActive: false } : stage)),
    );

    expect(names(tab)).toEqual(['02/11 PUNTA']);
    tab.view.set('retired');
    expect(names(tab)).toEqual(['01/11 PUNTA', 'Çilada', 'İş bitti']);
  });
});

/** Sixty stages in use, named so the alphabetical order is the number order. */
const MANY: ProductionStageDto[] = Array.from({ length: 60 }, (_, i) => ({
  id: 100 + i,
  name: `Aşama ${String(i).padStart(2, '0')}`,
  sortOrder: i,
  color: 'Orange' as const,
  isActive: true,
}));

describe('StagesTab — the pages', () => {
  it('holds twenty-five stages to a page', () => {
    const tab = render(MANY);

    expect(tab.shown().length).toBe(60);
    expect(tab.first()).toBe(0);
  });

  it('starts over on the first page when the list or the search changes', () => {
    const tab = render(MANY);
    tab.first.set(50);

    tab.search.set('Aşama 0');
    expect(tab.first()).toBe(0);

    tab.first.set(0);
    tab.search.set('');
    tab.first.set(25);
    tab.view.set('retired');
    expect(tab.first()).toBe(0);
  });

  // The page the owner is working on stays when a row of it is turned off — the list shrinks by one.
  it('keeps the page when a stage on it is turned off, and falls back to the last page there is', () => {
    const tab = render(MANY);
    tab.first.set(50);

    tab.rows.update((rows) => rows.map((row) => (row.id === 100 ? { ...row, isActive: false } : row)));
    expect(tab.first()).toBe(50);

    // Ten stages left on the last page, and then none of them: the page before it.
    tab.rows.update((rows) => rows.map((row) => (row.id >= 150 ? { ...row, isActive: false } : row)));
    expect(tab.first()).toBe(25);
  });
});

describe('StagesTab — the search', () => {
  it('finds a stage whatever its case and Turkish marks', () => {
    const tab = render();

    tab.search.set('cilada');
    expect(names(tab)).toEqual(['Çilada']);

    tab.search.set('PUNTA');
    expect(names(tab)).toEqual(['02/11 PUNTA']);
  });

  it('finds in the list on show only', () => {
    const tab = render();
    tab.view.set('retired');

    tab.search.set('is bitti');
    expect(names(tab)).toEqual(['İş bitti']);
    tab.search.set('cilada');
    expect(names(tab)).toEqual([]);
  });

  it('says what is missing: a search with no find, or a list with none in it', () => {
    const tab = render([STAGES[0]]);

    tab.search.set('zzz');
    expect(tab.emptyMessage()).toBe('orderTracking.stages.noneFound');

    tab.search.set('');
    tab.view.set('retired');
    expect(tab.emptyMessage()).toBe('orderTracking.stages.noneRetired');
  });
});
