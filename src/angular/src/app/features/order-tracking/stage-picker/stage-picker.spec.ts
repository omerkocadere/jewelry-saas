import { HttpErrorResponse } from '@angular/common/http';
import { signal, type Signal, type WritableSignal } from '@angular/core';
import { TestBed, type ComponentFixture } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import type { OrderTrackingSetupDto, ProductionStageDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { Select } from 'primeng/select';
import { of, Subject, throwError, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { STAGE_NAME_MAX } from '../stage-names';
import { StagePicker } from './stage-picker';

const STAGES: ProductionStageDto[] = [
  { id: 1, name: 'Çilada', sortOrder: 0, color: 'Orange' },
  { id: 2, name: '02/11 PUNTA', sortOrder: 0, color: 'Orange' },
];

const ADDED: ProductionStageDto = { id: 42, name: 'P19', sortOrder: 0, color: 'Orange' };

const DUPLICATE_NAME = 'OrderTracking.Lookup.DuplicateName';

/** The server's answer to a name some stage has — the 409 the picker reacts to by picking that stage. */
const duplicate = () =>
  throwError(() => new HttpErrorResponse({ status: 409, error: { code: DUPLICATE_NAME } }));

/** What the picker's own state is, which its template reads and a spec has to as well. */
interface Seams {
  value: WritableSignal<number | null>;
  filterText: WritableSignal<string>;
  options: Signal<{ id: number; name: string }[]>;
  boxValue: WritableSignal<number | null>;
  adding: WritableSignal<boolean>;
  pick(id: number | null): Promise<void>;
}

/** What the picker asks of the server, so a spec can answer it and read what was asked. */
interface Fakes {
  addProductionStage?: (body: { name: string }) => Observable<ProductionStageDto>;
  getOrderTrackingSetup?: () => Observable<Pick<OrderTrackingSetupDto, 'stages'>>;
}

function render(fakes: Fakes = {}, real = false, stages: ProductionStageDto[] = STAGES) {
  const api = {
    addProductionStage: vi.fn(
      fakes.addProductionStage ??
        (() => {
          throw new Error('the picker asked the server to add a stage');
        }),
    ),
    getOrderTrackingSetup: vi.fn(
      fakes.getOrderTrackingSetup ??
        (() => {
          throw new Error('the picker asked the server for the setup');
        }),
    ),
  };
  // As the panel's lookups behave: a stage added, or a setup put, is what the rows read from then on.
  const setup = signal<Pick<OrderTrackingSetupDto, 'stages'> | null>({ stages });
  const lookups = {
    setup,
    addStage: vi.fn((stage: ProductionStageDto) =>
      setup.update((held) => held && { stages: [...held.stages, stage] }),
    ),
    put: vi.fn((next: Pick<OrderTrackingSetupDto, 'stages'>) => setup.set(next)),
  };
  TestBed.configureTestingModule({
    imports: [StagePicker],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: api },
      { provide: OrderTrackingLookups, useValue: lookups },
    ],
  });
  // What the box draws is PrimeNG's business: the picker's own state is what is under test — but for the specs that
  // read the box itself (`real`), which are the template's own wiring.
  if (!real) TestBed.overrideComponent(StagePicker, { set: { template: '', imports: [] } });
  // The words the drawn rows read; the other specs read keys.
  TestBed.inject(TranslocoService).setTranslation({
    'orderTracking.stagePicker.add': '‘{{ name }}’ aşamasını ekle',
    'orderTracking.list.withoutStage': 'Aşama verilmemiş',
    'orderTracking.field.stage': 'Aşama',
  });
  const fixture = TestBed.createComponent(StagePicker);
  fixture.detectChanges();
  return { picker: fixture.componentInstance as unknown as Seams, api, lookups, fixture };
}

/** The ids the picker offers, in the order it offers them. */
const ids = (picker: Seams) => picker.options().map((option) => option.id);

describe('StagePicker — the rows', () => {
  it('offers "no stage yet" first, then every stage', () => {
    // Fails if: "Aşama verilmemiş" is dropped or moved after the stages, or the stages are not the setup's.
    expect(ids(render().picker)).toEqual([0, 1, 2]);
  });

  it('offers to add a name no stage has, as the first row', () => {
    // Fails if: the add row is appended after the stages.
    const { picker } = render();

    picker.filterText.set('P19');

    expect(picker.options()[0]).toEqual({ id: -1, name: 'P19' });
    expect(ids(picker)).toEqual([-1, 0, 1, 2]);
  });

  it('adds the name as it reads without the spaces round it', () => {
    // Fails if: the add row carries the box's text untrimmed, so the stage would be saved with its spaces.
    const { picker } = render();

    picker.filterText.set('  P19 ');

    expect(picker.options()[0]).toEqual({ id: -1, name: 'P19' });
  });

  it('offers no add row for a name a stage has, its case and Turkish marks aside', () => {
    // Fails if: the comparison is exact or case-only.
    const { picker } = render();

    for (const typed of ['cilada', 'ÇİLADA', ' 02/11 punta ', 'Çilada']) {
      picker.filterText.set(typed);
      expect(ids(picker), typed).not.toContain(-1);
    }
  });

  it('offers no add row for a blank or over-long name, and one at the longest a stage takes', () => {
    // Fails if: the add row offers a name the server refuses (blank, past 100 letters), or the cap is off by one.
    const { picker } = render();

    for (const typed of ['', '   ', 'x'.repeat(STAGE_NAME_MAX + 1)]) {
      picker.filterText.set(typed);
      expect(ids(picker), JSON.stringify(typed)).not.toContain(-1);
    }

    picker.filterText.set('x'.repeat(STAGE_NAME_MAX));
    expect(picker.options()[0].id).toBe(-1);
  });

  it('offers only "no stage yet" while the panel has no setup', () => {
    // Fails if: the rows read the setup without the null it has while on its way or failed.
    const { picker, lookups } = render();
    lookups.setup.set(null);

    expect(ids(picker)).toEqual([0]);
  });
});

describe('StagePicker — a pick', () => {
  it('passes a picked stage straight on', async () => {
    // Fails if: a plain pick goes to the server, or is not handed to the parent.
    const { picker, api } = render();

    await picker.pick(2);
    expect(picker.value()).toBe(2);

    await picker.pick(0);
    expect(picker.value()).toBe(0);

    expect(api.addProductionStage).not.toHaveBeenCalled();
    expect(api.getOrderTrackingSetup).not.toHaveBeenCalled();
  });

  it('adds the stage, takes it into the panel and picks it', async () => {
    // Fails if: the add row sends anything but the name typed, the stage is not handed to the panel before it is
    // picked (the box would hold an id no row has), or the typed name lingers after the add.
    const { picker, api, lookups } = render({ addProductionStage: () => of(ADDED) });
    let pickedWhenTaken: number | null | undefined;
    lookups.addStage.mockImplementation(() => (pickedWhenTaken = picker.value()));
    picker.filterText.set('P19');

    await picker.pick(-1);

    expect(api.addProductionStage).toHaveBeenCalledExactlyOnceWith({ name: 'P19' });
    expect(lookups.addStage).toHaveBeenCalledExactlyOnceWith(ADDED);
    expect(pickedWhenTaken).toBeNull();
    expect(picker.value()).toBe(42);
    expect(picker.boxValue()).toBe(42);
    expect(picker.adding()).toBe(false);
    expect(picker.filterText()).toBe('');
  });

  it('shuts the box while the add is out, and opens it with the answer', async () => {
    // Fails if: the box stays open to another pick while the request is in flight (two adds of one name racing).
    const answer = new Subject<ProductionStageDto>();
    const { picker } = render({ addProductionStage: () => answer });
    picker.filterText.set('P19');

    const picking = picker.pick(-1);
    expect(picker.adding()).toBe(true);
    expect(picker.boxValue()).toBe(-1);

    answer.next(ADDED);
    answer.complete();
    await picking;

    expect(picker.adding()).toBe(false);
  });

  it('picks the existing stage when the name was taken meanwhile', async () => {
    // Fails if: a 409 leaves the box empty, or the existing stage is not found by the folded name.
    const setup = {
      stages: [...STAGES, { id: 7, name: 'p19', sortOrder: 0, color: 'Blue' as const }],
    };
    const { picker, api, lookups } = render({
      addProductionStage: duplicate,
      getOrderTrackingSetup: () => of(setup),
    });
    picker.filterText.set('P19');

    await picker.pick(-1);

    expect(api.getOrderTrackingSetup).toHaveBeenCalledOnce();
    expect(lookups.put).toHaveBeenCalledExactlyOnceWith(setup);
    expect(lookups.addStage).not.toHaveBeenCalled();
    expect(picker.value()).toBe(7);
    expect(picker.boxValue()).toBe(7);
    expect(picker.adding()).toBe(false);
  });

  // Fails if: a failed re-read, or a setup without the stage, leaves the box on the add row or the picker shut.
  it.each<[string, () => Observable<Pick<OrderTrackingSetupDto, 'stages'>>]>([
    ['the re-read fails', () => throwError(() => new HttpErrorResponse({ status: 500 }))],
    ['the setup read has no such stage', () => of({ stages: STAGES })],
  ])(
    'puts the box back when the name was taken but the stage is not found: %s',
    async (_, reread) => {
      const { picker } = render({ addProductionStage: duplicate, getOrderTrackingSetup: reread });
      picker.filterText.set('P19');

      await picker.pick(-1);

      expect(picker.value()).toBeNull();
      expect(picker.boxValue()).toBeNull();
      expect(picker.adding()).toBe(false);
    },
  );

  it('puts the box back when the add is refused otherwise', async () => {
    // Fails if: a refusal other than the taken name leaves the box on the add row, picks something, or asks again.
    const { picker, api, lookups } = render({
      addProductionStage: () =>
        throwError(
          () =>
            new HttpErrorResponse({ status: 400, error: { code: 'OrderTracking.Lookup.Invalid' } }),
        ),
    });
    picker.filterText.set('P19');

    await picker.pick(-1);

    expect(picker.value()).toBeNull();
    expect(picker.boxValue()).toBeNull();
    expect(picker.adding()).toBe(false);
    expect(api.getOrderTrackingSetup).not.toHaveBeenCalled();
    expect(lookups.addStage).not.toHaveBeenCalled();
  });

  it('asks for nothing when the add row is picked with no name left to add', async () => {
    // Fails if: a pick of the add row sends a name the box no longer offers (blank, or one a stage has meanwhile).
    const { picker, api } = render();

    await picker.pick(-1);

    expect(api.addProductionStage).not.toHaveBeenCalled();
    expect(picker.value()).toBeNull();
    expect(picker.boxValue()).toBeNull();
    expect(picker.adding()).toBe(false);
  });

  it('sends one request however many times the add row is picked while it is out', async () => {
    // Fails if: a second pick of the add row while the first request is pending sends the same name again.
    const answer = new Subject<ProductionStageDto>();
    const { picker, api } = render({ addProductionStage: () => answer });
    picker.filterText.set('P19');

    const first = picker.pick(-1);
    await picker.pick(-1);
    expect(api.addProductionStage).toHaveBeenCalledOnce();

    answer.next(ADDED);
    answer.complete();
    await first;
    expect(picker.value()).toBe(42);
  });

  it('does not take a failure of its own, after the server made the stage, for a refusal', async () => {
    // Fails if: the try wraps more than the request, so a throw in taking the stage in is swallowed as a refused add.
    const { picker, lookups } = render({ addProductionStage: () => of(ADDED) });
    lookups.addStage.mockImplementation(() => {
      throw new Error('the panel broke');
    });
    picker.filterText.set('P19');

    await expect(picker.pick(-1)).rejects.toThrow('the panel broke');

    expect(picker.adding()).toBe(false);
    expect(picker.value()).toBeNull();
    expect(picker.boxValue()).toBeNull();
  });

  it('puts the box back to the stage it held when the add is refused', async () => {
    // Fails if: the revert writes null (or nothing) instead of the stage the piece had.
    const { picker } = render({
      addProductionStage: () => throwError(() => new HttpErrorResponse({ status: 500 })),
    });
    picker.value.set(2);
    picker.filterText.set('P19');

    await picker.pick(-1);

    expect(picker.value()).toBe(2);
    expect(picker.boxValue()).toBe(2);
  });
});

// jsdom has no `matchMedia`, which PrimeNG's overlay asks before it draws a panel — on the document's own window —
// nor `scrollIntoView`, which the select calls on a row as its panel opens.
beforeAll(() => {
  Object.defineProperty(document.defaultView, 'matchMedia', {
    configurable: true,
    writable: true,
    value: (query: string): Partial<MediaQueryList> => ({
      matches: false,
      media: query,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }),
  });
  Element.prototype.scrollIntoView ??= () => undefined;
});

/** The picker as drawn, with the PrimeNG select it holds. */
function drawn(fakes: Fakes = {}, stages: ProductionStageDto[] = STAGES) {
  const made = render(fakes, true, stages);
  const select = () =>
    made.fixture.debugElement.query(By.directive(Select)).componentInstance as Select;
  return { ...made, select };
}

describe('StagePicker — the box', () => {
  it('is a filtered select that forgets its filter when it closes', () => {
    // Fails if: the filter is dropped, or the select keeps its own filter on after the picker has forgotten the
    // text — the list would be cut by words the add row no longer reads.
    const { select } = drawn();

    expect(select().filter()).toBe(true);
    expect(select().resetFilterOnHide()).toBe(true);
    expect(select().optionValue()).toBe('id');
  });

  it('reads the text typed in the filter, and forgets it when the panel has closed', () => {
    // Fails if: (onFilter) or (onHide) is not wired — the add row would never show, or would outlive the panel.
    const { picker, select, fixture } = drawn();

    select().onFilter.emit({ originalEvent: new Event('input'), filter: 'P19' });
    expect(picker.filterText()).toBe('P19');
    expect(ids(picker)).toEqual([-1, 0, 1, 2]);

    select().onHide.emit({} as never);
    fixture.detectChanges();
    expect(picker.filterText()).toBe('');
  });

  it('is shut while a stage is being added, and when the parent says so', () => {
    // Fails if: the box is bound to neither `adding` nor the `disabled` input, or does not show it is busy.
    const { picker, select, fixture } = drawn();
    expect(select().$disabled()).toBe(false);
    expect(select().loading()).toBeFalsy();

    picker.adding.set(true);
    fixture.detectChanges();
    expect(select().$disabled()).toBe(true);
    expect(select().loading()).toBe(true);

    picker.adding.set(false);
    fixture.componentRef.setInput('disabled', true);
    fixture.detectChanges();
    expect(select().$disabled()).toBe(true);
  });

  it('draws the add row as a plus and the name, and the other rows as their names', () => {
    // Fails if: the add row is drawn as a plain name (a stage's name and an offer to add it look alike), or loses
    // the typed name.
    const { picker, select, fixture } = drawn();
    picker.filterText.set('P19');
    fixture.detectChanges();

    select().show();
    fixture.detectChanges();

    const rows = Array.from(
      fixture.nativeElement.querySelectorAll('li[role="option"]'),
    ) as HTMLElement[];
    expect(rows.map((row) => row.textContent?.trim())).toEqual([
      '‘P19’ aşamasını ekle',
      'Aşama verilmemiş',
      'Çilada',
      '02/11 PUNTA',
    ]);
    expect(rows[0].querySelector('i.pi-plus')).not.toBeNull();
    expect(rows[1].querySelector('i.pi-plus')).toBeNull();
  });
});

/** Stages named with Turkish letters, as a tenant keys them in. */
const TURKISH: ProductionStageDto[] = [
  { id: 1, name: 'Çilada', sortOrder: 0, color: 'Orange' },
  { id: 2, name: '02/11 PUNTA', sortOrder: 0, color: 'Orange' },
  { id: 3, name: 'İş bitti', sortOrder: 0, color: 'Orange' },
  { id: 4, name: 'Şişli çıta', sortOrder: 0, color: 'Orange' },
];

/** The closed box's text: the stage it shows, or its placeholder. */
const shown = (fixture: ComponentFixture<unknown>) =>
  (fixture.nativeElement.querySelector('[role="combobox"]') as HTMLElement).textContent?.trim();

/** The rows on show in the open panel. */
const rowsOf = (fixture: ComponentFixture<unknown>) =>
  Array.from(fixture.nativeElement.querySelectorAll('li[role="option"]')) as HTMLElement[];

/** What a person does on the phone: opens the box and types into its own filter box. */
function openAndType(fixture: ComponentFixture<unknown>, select: Select, typed: string): void {
  select.show();
  fixture.detectChanges();
  const filter = fixture.nativeElement.querySelector('input[role="searchbox"]') as HTMLInputElement;
  filter.value = typed;
  filter.dispatchEvent(new Event('input'));
  fixture.detectChanges();
}

/**
 * The box after its first render has settled: ngModel writes the first value to the select a tick after the first
 * change detection, and a person cannot tap before that — a spec that does would have its tap overwritten.
 */
const settled = async (fixture: ComponentFixture<unknown>) => {
  await fixture.whenStable();
  fixture.detectChanges();
};

/** Runs `check` again after each change detection until it holds: ngModel writes a value to the select a tick later. */
const eventually = (fixture: ComponentFixture<unknown>, check: () => void) =>
  vi.waitFor(() => {
    fixture.detectChanges();
    check();
  });

/** The box typed into, and the text of every row left on show. The real template, select and filter input. */
async function typeAndRead(
  typed: string,
  stages: ProductionStageDto[] = TURKISH,
): Promise<string[]> {
  const { select, fixture } = drawn({}, stages);
  await settled(fixture);
  openAndType(fixture, select(), typed);
  return rowsOf(fixture).map((row) => row.textContent?.trim() ?? '');
}

describe('StagePicker — typing a name', () => {
  // A phone keyboard types "cilada" for "Çilada": the stage must be there to pick, and not offered as new.
  it.each([
    ['cilada', 'Çilada'],
    ['Çilada', 'Çilada'],
    ['ÇİLADA', 'Çilada'],
    ['ÇILADA', 'Çilada'],
    ['  cilada ', 'Çilada'],
    ['is bitti', 'İş bitti'],
    ['İŞ BİTTİ', 'İş bitti'],
    ['sisli cita', 'Şişli çıta'],
    ['SISLI CITA', 'Şişli çıta'],
    ['ŞİŞLİ ÇITA', 'Şişli çıta'],
  ])('shows the existing stage, and no add row, for %j', async (typed, stage) => {
    // Fails if: a name typed without its Turkish marks or in another case finds no stage in the list, or is
    // offered as a new stage although one has it — a dead end: an empty list and no way forward.
    expect(await typeAndRead(typed)).toEqual([stage]);
  });

  it.each([
    ['P19', ['‘P19’ aşamasını ekle']],
    ['punta', ['‘punta’ aşamasını ekle', '02/11 PUNTA']],
    ['cil', ['‘cil’ aşamasını ekle', 'Çilada']],
  ])('puts the add row first for a name no stage has: %j', async (typed, rows) => {
    // Fails if: a new name shows no add row, or the add row sits under the stages that match it.
    expect(await typeAndRead(typed)).toEqual(rows);
  });
});

describe('StagePicker — through the real box', () => {
  const refused = () =>
    throwError(
      () => new HttpErrorResponse({ status: 400, error: { code: 'OrderTracking.Lookup.Invalid' } }),
    );

  it('adds the typed name when its row is tapped, and the box shows the new stage', async () => {
    // Fails if: a tap on a row is not heard by the picker, the add sends anything but the name typed, or the box does
    // not end on the stage that was added.
    const { picker, api, select, fixture } = drawn({ addProductionStage: () => of(ADDED) });
    await settled(fixture);
    openAndType(fixture, select(), 'P19');

    rowsOf(fixture)[0].click();

    await eventually(fixture, () => expect(picker.value()).toBe(42));
    expect(api.addProductionStage).toHaveBeenCalledExactlyOnceWith({ name: 'P19' });
    await eventually(fixture, () => expect(shown(fixture)).toBe('P19'));
  });

  it.each<[string, number | null, string]>([
    ['a stage held', 2, '02/11 PUNTA'],
    ['none held', null, 'Aşama'],
  ])('shows what the picker holds again when the add is refused: %s', async (_, held, label) => {
    // Fails if: after a refused add the box and the model disagree — the select left on the add row it moved to, so
    // it shows another stage, or none, than the one the picker holds.
    const { picker, api, select, fixture } = drawn({ addProductionStage: refused });
    await settled(fixture);
    fixture.componentRef.setInput('value', held);
    await eventually(fixture, () => expect(shown(fixture)).toBe(label));
    openAndType(fixture, select(), 'P19');

    rowsOf(fixture)[0].click();

    await vi.waitFor(() => expect(api.addProductionStage).toHaveBeenCalledOnce());
    await eventually(fixture, () => expect(picker.adding()).toBe(false));
    await eventually(fixture, () => expect(shown(fixture)).toBe(label));
    expect(picker.value()).toBe(held);
  });

  it.each<[number, string]>([
    [2, '02/11 PUNTA'],
    [0, 'Aşama verilmemiş'],
  ])('takes a tapped stage row as it is, and shows it: %j', async (id, label) => {
    // Fails if: a tap on a plain row is not handed to the parent, or reaches the server, or the box shows another row.
    const { picker, api, select, fixture } = drawn();
    await settled(fixture);
    select().show();
    fixture.detectChanges();

    rowsOf(fixture)
      .find((row) => row.textContent?.trim() === label)
      ?.click();

    await eventually(fixture, () => expect(picker.value()).toBe(id));
    await eventually(fixture, () => expect(shown(fixture)).toBe(label));
    expect(api.addProductionStage).not.toHaveBeenCalled();
  });

  it('shows the existing stage when the name was taken meanwhile', async () => {
    // Fails if: after a 409 the box is left on the add row, or does not show the stage the re-read found.
    const found = { id: 7, name: 'p19', sortOrder: 0, color: 'Blue' as const };
    const { picker, select, fixture } = drawn({
      addProductionStage: duplicate,
      getOrderTrackingSetup: () => of({ stages: [...STAGES, found] }),
    });
    await settled(fixture);
    openAndType(fixture, select(), 'P19');

    rowsOf(fixture)[0].click();

    await eventually(fixture, () => expect(picker.value()).toBe(7));
    await eventually(fixture, () => expect(shown(fixture)).toBe('p19'));
  });
});
