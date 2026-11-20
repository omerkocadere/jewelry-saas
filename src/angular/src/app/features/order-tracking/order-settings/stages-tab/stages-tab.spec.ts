import type { OutputRef, Signal, WritableSignal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import type { ProductionStageDto, StagePiecesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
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
  counting: Signal<boolean>;
  changed: OutputRef<void>;
  confirmRemoval(stage: ProductionStageDto): Promise<void>;
  removalMessage(stage: ProductionStageDto, usage: StagePiecesDto): string;
  /** The fixture the tab came from: `render()` hands it back whether or not the template is drawn. */
  fixture: ComponentFixture<unknown>;
}

/** What the tab asks of the server and of the confirmation, so a spec can answer it and read what was asked. */
interface Fakes {
  saveProductionStage?: (body: unknown, options?: unknown) => Observable<number>;
  countProductionStagePieces?: (body: { stageIds: number[] }) => Observable<StagePiecesDto>;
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
          countProductionStagePieces: fakes.countProductionStagePieces,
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

});

// Any stage can be deleted, a piece standing on it or not; the owner is told what the delete does before it asks.
describe('StagesTab — deleting a stage', () => {
  it('asks how many pieces stand on the stage before it asks to delete it', async () => {
    // Fails if: the confirmation opens without reading the count first, or the delete is not sent as a list of the one id.
    const countProductionStagePieces = vi.fn(() => of({ pieces: 5, onOpenOrders: 2 }));
    const deleteProductionStages = vi.fn(() => of(1));
    const confirmDelete = vi.fn();
    const tab = render(STAGES, { countProductionStagePieces, deleteProductionStages, confirmDelete });

    await tab.confirmRemoval(STAGES[0]);

    expect(countProductionStagePieces).toHaveBeenCalledWith({ stageIds: [1] });
    expect(confirmDelete).toHaveBeenCalledTimes(1);
    const [operation, options] = confirmDelete.mock.calls[0] as [
      () => Observable<unknown>,
      { message: string },
    ];
    expect(options.message).toContain('orderTracking.stages.deleteMessage');
    expect(options.message).toContain('orderTracking.stages.deleteUsage');
    expect(deleteProductionStages).not.toHaveBeenCalled();

    operation();
    expect(deleteProductionStages).toHaveBeenCalledWith({ stageIds: [1] });
  });

  it('says no piece stands on it when none does', () => {
    // Fails if: a stage with no piece still gets the warning about pieces losing their stage.
    const tab = render();

    const message = tab.removalMessage(STAGES[0], { pieces: 0, onOpenOrders: 0 });

    expect(message).toContain('orderTracking.stages.deleteMessage');
    expect(message).toContain('orderTracking.stages.deleteUnused');
    expect(message).not.toContain('orderTracking.stages.deleteUsage');
  });

  it('drops the deleted row once deleted', async () => {
    // Fails if: the deleted stage's row stays in the list, or the panel is not told the stages changed.
    const confirmDelete = vi.fn();
    const tab = render(STAGES, {
      countProductionStagePieces: () => of({ pieces: 0, onOpenOrders: 0 }),
      confirmDelete,
    });
    const changed = vi.fn();
    tab.changed.subscribe(changed);

    await tab.confirmRemoval(STAGES[1]);
    const [, options] = confirmDelete.mock.calls[0] as [unknown, { onSuccess: () => void }];
    options.onSuccess();

    expect(tab.rows().map((row) => row.id)).toEqual([1, 3, 4]);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('asks nothing when the count cannot be read, and lets the trash button go again', async () => {
    // Fails if: a failed count still opens the confirmation, or leaves the counting flag up so the button stays off.
    const confirmDelete = vi.fn();
    const tab = render(STAGES, {
      countProductionStagePieces: () => throwError(() => new Error('refused')),
      confirmDelete,
    });

    await tab.confirmRemoval(STAGES[0]);

    expect(confirmDelete).not.toHaveBeenCalled();
    expect(tab.counting()).toBe(false);
  });
});
