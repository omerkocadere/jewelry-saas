import type { Signal, WritableSignal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import type { ProductionStageDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { StagesTab } from './stages-tab';

const STAGES: ProductionStageDto[] = [
  { id: 1, name: '02/11 PUNTA', sortOrder: 0, color: 'Orange' },
  { id: 2, name: 'Çilada', sortOrder: 1, color: 'Blue' },
  { id: 3, name: '01/11 PUNTA', sortOrder: 2, color: 'Orange' },
  { id: 4, name: 'İş bitti', sortOrder: 3, color: 'Green' },
];

/** The tab's own state, which its template reads and a spec has to as well. */
interface Seams {
  rows: WritableSignal<ProductionStageDto[]>;
  search: WritableSignal<string>;
  shown: Signal<ProductionStageDto[]>;
  first: WritableSignal<number>;
  emptyMessage: Signal<string>;
  newStage: WritableSignal<{ name: string }>;
  newStageForm: FieldTree<{ name: string }>;
  remove(stage: ProductionStageDto): void;
  /** Only in a `drawn` render: the fixture the tab came from. */
  fixture: ComponentFixture<unknown>;
}

/** What the tab asks of the server and of the confirmation, so a spec can answer it and read what was asked. */
interface Fakes {
  saveProductionStage?: (body: unknown, options?: unknown) => Observable<number>;
  deleteProductionStages?: (body: { stageIds: number[] }) => Observable<number>;
  confirmDelete?: (operation: () => Observable<unknown>, options: { onSuccess?: () => void }) => void;
}

function render(stages: ProductionStageDto[] = STAGES, fakes: Fakes = {}, drawn = false) {
  TestBed.configureTestingModule({
    imports: [StagesTab],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          saveProductionStage: fakes.saveProductionStage,
          deleteProductionStages: fakes.deleteProductionStages,
        },
      },
      { provide: ConfirmDialogHelper, useValue: { confirmDelete: fakes.confirmDelete } },
    ],
  });
  // What the tab draws is PrimeNG's business: its own state is what is under test — but for the one spec that types in
  // the search box (`drawn`), which is the template's own wiring.
  if (!drawn) TestBed.overrideComponent(StagesTab, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(StagesTab);
  fixture.componentRef.setInput('stages', stages);
  fixture.detectChanges();
  return Object.assign(fixture.componentInstance as unknown as Seams, { fixture });
}

const names = (tab: Seams) => tab.shown().map((stage) => stage.name);

// No stage is turned off any more: every stage is on the one list, in Turkish alphabetical order.
describe('StagesTab — the list', () => {
  it('shows every stage in one list, in Turkish alphabetical order', () => {
    // Fails if: the list is still split in use and turned off, or is not sorted the way every list of stages is.
    expect(names(render())).toEqual(['01/11 PUNTA', '02/11 PUNTA', 'Çilada', 'İş bitti']);
  });

  // An added stage takes its place in the alphabet; a deleted one is gone from the list at once.
  it('follows the rows: an added stage takes its place and a deleted one goes', () => {
    // Fails if: the list is read from the stages given instead of the rows the owner changes.
    const tab = render();
    tab.rows.update((rows) => [...rows, { id: 9, name: 'Aşama', sortOrder: 4, color: 'Orange' }]);
    expect(names(tab)).toEqual(['01/11 PUNTA', '02/11 PUNTA', 'Aşama', 'Çilada', 'İş bitti']);

    tab.rows.update((rows) => rows.filter((row) => row.id !== 2));
    expect(names(tab)).toEqual(['01/11 PUNTA', '02/11 PUNTA', 'Aşama', 'İş bitti']);
  });
});

/** Sixty stages, named so the alphabetical order is the number order. */
const MANY: ProductionStageDto[] = Array.from({ length: 60 }, (_, i) => ({
  id: 100 + i,
  name: `Aşama ${String(i).padStart(2, '0')}`,
  sortOrder: i,
  color: 'Orange' as const,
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
  });

  // The page the owner is working on stays when a row of it is deleted — the list shrinks by one.
  it('keeps the page when a stage on it is deleted, and falls back to the last page there is', () => {
    // Fails if: a deleted row sends the owner back to the first page, or leaves a page past the last.
    const tab = render(MANY);
    tab.first.set(50);

    tab.rows.update((rows) => rows.filter((row) => row.id !== 100));
    expect(tab.first()).toBe(50);

    // Ten stages left on the last page, and then none of them: the page before it.
    tab.rows.update((rows) => rows.filter((row) => row.id < 150));
    expect(tab.first()).toBe(25);
  });
});

describe('StagesTab — the search', () => {
  it('finds a stage whatever its case and Turkish marks', () => {
    const tab = render();

    tab.search.set('cilada');
    expect(names(tab)).toEqual(['Çilada']);

    tab.search.set('PUNTA');
    expect(names(tab)).toEqual(['01/11 PUNTA', '02/11 PUNTA']);

    tab.search.set('is bitti');
    expect(names(tab)).toEqual(['İş bitti']);
  });

  it('says what is missing: a search with no find, or a tenant with no stage', () => {
    // Fails if: the empty list still names a view (in use or turned off) that no longer exists.
    const tab = render([]);
    expect(tab.emptyMessage()).toBe('orderTracking.stages.none');

    tab.search.set('zzz');
    expect(tab.emptyMessage()).toBe('orderTracking.stages.noneFound');
  });
});

describe('StagesTab — the search box', () => {
  // The box is bound to the search signal both ways: a letter typed in it narrows the list.
  it('narrows the list as the owner types in the box', async () => {
    // Fails if: the search box is not bound to the tab's search signal.
    const tab = render(STAGES, {}, true);
    const box: HTMLInputElement = tab.fixture.nativeElement.querySelector('input[type="search"]');

    box.value = 'cilada';
    box.dispatchEvent(new Event('input'));
    await tab.fixture.whenStable();

    expect(tab.search()).toBe('cilada');
    expect(names(tab)).toEqual(['Çilada']);
  });
});

describe('StagesTab — the changes', () => {
  // The settings add is the owner's own path (rename, recolour, delete stay on it); a stage is born orange.
  it('adds a stage by its name, orange, with nothing but what the server reads', async () => {
    // Fails if: the add still sends the retired flag, or the new row carries one.
    const saveProductionStage = vi.fn(() => of(9));
    const tab = render(STAGES, { saveProductionStage });
    tab.newStage.set({ name: '  P19  ' });

    await submit(tab.newStageForm);

    expect(saveProductionStage).toHaveBeenCalledWith(
      { id: null, name: 'P19', sortOrder: 4, color: 'Orange' },
      expect.anything(),
    );
    expect(tab.rows().at(-1)).toEqual({ id: 9, name: 'P19', sortOrder: 4, color: 'Orange' });
  });

  // Any stage can be deleted, a piece standing on it or not: the delete is one id in the bulk call.
  it('deletes one stage as a list of one id, and drops its row when the owner confirms', () => {
    // Fails if: the single delete does not send the stage's id as a list of one, or leaves its row.
    const deleteProductionStages = vi.fn(() => of(1));
    const confirmDelete = vi.fn();
    const tab = render(STAGES, { deleteProductionStages, confirmDelete });

    tab.remove(STAGES[1]);
    expect(deleteProductionStages).not.toHaveBeenCalled();

    const [operation, options] = confirmDelete.mock.calls[0] as [
      () => Observable<unknown>,
      { onSuccess: () => void },
    ];
    operation();
    expect(deleteProductionStages).toHaveBeenCalledWith({ stageIds: [2] });

    options.onSuccess();
    expect(tab.rows().map((row) => row.id)).toEqual([1, 3, 4]);
  });
});
