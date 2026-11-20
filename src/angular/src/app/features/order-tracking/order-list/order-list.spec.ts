import { Location } from '@angular/common';
import { signal, type Signal, type WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRoute,
  convertToParamMap,
  provideRouter,
  Router,
  type Params,
} from '@angular/router';
import type {
  OrderLineChoicesDto,
  OrdersChanged,
  PaginatedListOfTrackedOrderListItemDto,
  TrackedOrderListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { OrderArrivals } from '@core/services/order-arrivals';
import { OrderCallBackAlerts } from '@core/services/order-call-back-alerts';
import { OrderConflictAlerts } from '@core/services/order-conflict-alerts';
import { OrderDuplicateAlerts } from '@core/services/order-duplicate-alerts';
import { NavigationStore, SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { EMPTY, firstValueFrom, NEVER, of, Subject, type Observable } from 'rxjs';
import { beforeAll, describe, expect, it, vi } from 'vitest';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { OrderList } from './order-list';

/** The list's own methods and signals, which its template reaches and a spec has to as well. */
interface Internals {
  openRow(event: MouseEvent, orderId: number): void;
  openOrderId: WritableSignal<number | null>;
  showAllOrders(): void;
  toggleDuplicates(): void;
  toggleConflicts(): void;
  toggleDhlConflicts(): void;
  draft: WritableSignal<Record<string, unknown>>;
  orders: { sortField: Signal<string | undefined>; sortOrder: Signal<number> };
  phoneSort: Signal<string | undefined>;
  setPhoneSort(key: string): void;
  callOptions: Signal<{ label: string; value: string }[]>;
  stageOptions: Signal<{ id: number; name: string }[]>;
  anyStage: Signal<boolean>;
  filterForm: { stageIds(): { value(): number[] } };
  stagesLabel(ids: number[]): string;
  chainTypeOptions: Signal<{ label: string; value: string }[]>;
  sizeOptions: Signal<{ label: string; value: string }[]>;
  figureOptions: Signal<{ label: string; value: string }[]>;
  platingOptions: Signal<{ label: string; value: string }[]>;
  orderNoteOptions: Signal<{ name: string }[]>;
}

/**
 * The list without its template: the service answers what `api` gives — everything else stays pending — the address
 * holds `query`, and the stream's changes come from `changed$`.
 */
function render({
  api = {},
  query = {},
  changed$ = EMPTY,
  dhlOn,
  stages,
  orderNotes,
}: {
  api?: Partial<Record<keyof OrderTrackingService, unknown>>;
  query?: Params;
  changed$?: Observable<OrdersChanged>;
  /** The tenant's DHL switch; left out, the setup has not been read yet. */
  dhlOn?: boolean;
  /** The tenant's production stages; given, the setup has been read, with the DHL switch off unless `dhlOn` says so. */
  stages?: { id: number; name: string }[];
  /** The tenant's ready-made order notes; given, the setup has been read, as with `stages`. */
  orderNotes?: string[];
} = {}) {
  // What the list draws is its children's business: here the desk row's click alone.
  TestBed.overrideComponent(OrderList, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: ActivatedRoute,
        useValue: { snapshot: { queryParamMap: convertToParamMap(query) } },
      },
      {
        provide: OrderTrackingService,
        useValue: {
          getOrderTrackingSetup: () => NEVER,
          getTurkeyPlaces: () => NEVER,
          getTrackedOrders: () => NEVER,
          ...api,
        },
      },
      { provide: OrderArrivals, useValue: { arrived$: EMPTY, changed$, resynced$: EMPTY } },
      {
        provide: OrderDuplicateAlerts,
        useValue: { count: signal(0) },
      },
      {
        provide: OrderCallBackAlerts,
        useValue: { count: signal(0), refresh: () => undefined },
      },
      {
        provide: OrderConflictAlerts,
        useValue: { count: signal(0), dhlCount: signal(0), refresh: () => undefined },
      },
      {
        provide: OrderTrackingLookups,
        useValue: {
          setup: signal(
            dhlOn === undefined && !stages && !orderNotes
              ? null
              : {
                  dhl: { on: dhlOn ?? false },
                  kinds: [],
                  stages: stages ?? [],
                  choices: { orderNoteChoices: orderNotes ?? [] },
                },
          ),
          places: signal([]),
        },
      },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  });
  const fixture = TestBed.createComponent(OrderList);
  return fixture.componentInstance as unknown as Internals;
}

/** A click on the desk row, landing on the element `selector` picks in a row holding a duplicate icon. */
function clickOn(selector: string): MouseEvent {
  const row = document.createElement('tr');
  row.innerHTML =
    '<td><a>#1005</a><app-duplicate-icon><button><i></i></button></app-duplicate-icon></td><td>Ayşe</td>';
  const event = new MouseEvent('click', { bubbles: true });
  row.querySelector(selector)!.dispatchEvent(event);
  return event;
}

describe('OrderList — a desk row', () => {
  // A tap on "Mükerrer olabilir" opens its words; the order under it stays shut. A click elsewhere on the row opens it.
  it('opens the order on a click, but not on a click on its duplicate icon', () => {
    const list = render();

    list.openRow(clickOn('app-duplicate-icon i'), 5);
    expect(list.openOrderId()).toBeNull();

    list.openRow(clickOn('td:last-child'), 5);
    expect(list.openOrderId()).toBe(5);
  });
});

describe('OrderList — the order open in the drawer', () => {
  // The edit page's way back is history: the entry a click-opened drawer sits on says nothing of the order, so Back
  // would land on a list with no drawer. "Güncelle" writes the order onto that entry as it leaves; the list opens on it
  // from the address, as it does for a link.
  it('writes the order onto the entry "Güncelle" leaves, and keeps the entry’s state', () => {
    const list = render() as unknown as Internals & { leaveForEdit(orderId: number): void };
    const location = TestBed.inject(Location);
    // The router's stamp, which the back arrow asks, and the drawer's mark, which Back closes it by.
    const state = { navigationId: 3, modalDepth: 1 };
    vi.spyOn(location, 'getState').mockReturnValue(state);
    const replaceState = vi.spyOn(location, 'replaceState').mockImplementation(() => undefined);

    list.leaveForEdit(5);

    expect(replaceState).toHaveBeenCalledTimes(1);
    expect(replaceState).toHaveBeenCalledWith('/', 'order=5', state);
  });

  it('opens on the order its address names', () => {
    const list = render({ query: { order: '5' } });

    expect(list.openOrderId()).toBe(5);
  });

  it('leaves the address alone while a click opens and closes an order', () => {
    const list = render() as unknown as Internals & { onOrderChange(orderId: number | null): void };
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    TestBed.tick();
    const written = () =>
      (navigate.mock.calls.at(-1)![1] as { queryParams: Record<string, unknown> }).queryParams;

    // A rewrite of the address while the drawer opens or closes would trip the history guard that takes the drawer's
    // own entry back off (`ModalHistory.pop`), leaving a dead step for Back to walk.
    list.openRow(clickOn('td:last-child'), 5);
    TestBed.tick();
    expect(written()['order']).toBeNull();

    list.onOrderChange(null);
    TestBed.tick();
    expect(written()['order']).toBeNull();
  });
});

describe('OrderList — the stream', () => {
  // A change naming no order is the duplicate window moved: every row's "Mükerrer olabilir" may read otherwise, and
  // with "Mükerrerler" on, which rows there are. The list asks again, whatever filter is on.
  it.each([
    ['every order', {}],
    ['"Mükerrerler"', { duplicates: '1' }],
  ])('reads %s again on a change that names no order', async (_, query) => {
    vi.useFakeTimers();
    try {
      const changed$ = new Subject<OrdersChanged>();
      const getTrackedOrders = vi.fn(() => NEVER);
      render({ api: { getTrackedOrders }, query, changed$ });
      TestBed.tick();
      const asked = getTrackedOrders.mock.calls.length;
      expect(asked).toBeGreaterThan(0);

      changed$.next({ orderIds: [], duplicatesMayChange: true });
      await vi.advanceTimersByTimeAsync(1_000);
      TestBed.tick();

      expect(getTrackedOrders).toHaveBeenCalledTimes(asked + 1);
    } finally {
      vi.useRealTimers();
    }
  });
});

describe('OrderList — the status and DHL filters', () => {
  const asked = (query: Params, dhlOn?: boolean) => {
    const getTrackedOrders = vi.fn(() => NEVER);
    render({ api: { getTrackedOrders }, query, dhlOn });
    TestBed.tick();
    return (getTrackedOrders.mock.calls as unknown as [Record<string, unknown>][])[0][0];
  };

  it('sends an order status as Statuses, with no steps', () => {
    const params = asked({ status: 'Shipped' });

    expect(params['Statuses']).toEqual(['Shipped']);
    expect(params['CarrierSteps']).toBeUndefined();
  });

  // DHL's step and the order's state are two boxes, two questions: asked of the server as what they are, and both when both
  // are set.
  it('sends the DHL box as CarrierSteps, several at once, with no status of its own', () => {
    const params = asked({ dhl: 'Undelivered,ComingBack' }, true);

    expect(params['CarrierSteps']).toEqual(['Undelivered', 'ComingBack']);
    expect(params['Statuses']).toBeUndefined();
  });

  it('asks the status and the steps together when both are set', () => {
    const params = asked({ status: 'Shipped', dhl: 'Undelivered' }, true);

    expect(params['Statuses']).toEqual(['Shipped']);
    expect(params['CarrierSteps']).toEqual(['Undelivered']);
  });

  // The DHL box is gone once the tenant's switch is off: a step left in the address asks nothing, or the list would be
  // filtered by what the panel cannot show. Until the setup is read the switch is not known off, and the link keeps what it
  // says.
  it('lets the steps rest while the DHL switch is off, and keeps them until the setup is read', () => {
    expect(asked({ dhl: 'ComingBack' }, false)['CarrierSteps']).toBeUndefined();

    TestBed.resetTestingModule();
    expect(asked({ dhl: 'ComingBack' })['CarrierSteps']).toEqual(['ComingBack']);
  });

  it('keeps an order status whatever the DHL switch says', () => {
    expect(asked({ status: 'Shipped' }, false)['Statuses']).toEqual(['Shipped']);
  });

  it('lets go of a step DHL does not have, and of a link from before the two boxes', () => {
    expect(asked({ dhl: 'Lost,Undelivered' }, true)['CarrierSteps']).toEqual(['Undelivered']);

    TestBed.resetTestingModule();
    const old = asked({ status: 'dhl:Undelivered' }, true);
    expect(old['Statuses']).toBeUndefined();
    expect(old['CarrierSteps']).toBeUndefined();
  });
});

describe('OrderList — the stage filter', () => {
  const STAGES = [
    { id: 3, name: '02/11 PUNTA' },
    { id: 5, name: '03/11 PUNTA' },
    { id: 9, name: 'ESKİ PUNTA' },
  ];

  const asked = (query: Params) => {
    const getTrackedOrders = vi.fn(() => NEVER);
    render({ api: { getTrackedOrders }, query });
    TestBed.tick();
    return (getTrackedOrders.mock.calls as unknown as [Record<string, unknown>][])[0][0];
  };

  // The server takes the stages as ids, and "no stage yet" as a filter of its own, an alternative beside them.
  it('asks for the stages together, "no stage yet" beside them', () => {
    const params = asked({ stage: '3,5,0' });

    expect(params['StageIds']).toEqual([3, 5]);
    expect(params['WithoutStage']).toBe(true);
  });

  it('asks for "no stage yet" alone, without an id', () => {
    const params = asked({ stage: '0' });

    expect(params['StageIds']).toBeUndefined();
    expect(params['WithoutStage']).toBe(true);
  });

  // A link sent before the box took several holds one: `?stage=3`.
  it('opens an older link on its one stage', () => {
    const params = asked({ stage: '3' });

    expect(params['StageIds']).toEqual([3]);
    expect(params['WithoutStage']).toBeUndefined();
  });

  it('lets go of what is no id, once each, and asks nothing with none', () => {
    expect(asked({ stage: 'x,-1,07,,3,3' })['StageIds']).toEqual([3]);

    TestBed.resetTestingModule();
    const none = asked({});
    expect(none['StageIds']).toBeUndefined();
    expect(none['WithoutStage']).toBeUndefined();
  });

  it('writes the stages into the address joined, as it read them', () => {
    render({ query: { stage: '3,5,0' } });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    TestBed.tick();

    const written = (navigate.mock.calls.at(-1)![1] as { queryParams: Record<string, unknown> })
      .queryParams;
    expect(written['stage']).toBe('3,5,0');
  });

  const ids = (options: unknown[]) => options.map((stage) => (stage as { id: number }).id);

  // No stage is turned off any more: a deleted one is gone, so the box holds "no stage yet" and every stage there is.
  it('offers "no stage yet" and every stage, in one list', () => {
    // Fails if: a stage is still filtered out of the box.
    expect(ids(render({ stages: STAGES }).stageOptions())).toEqual([0, 3, 5, 9]);
  });

  // The stage filter's footer says why the box is empty only when the tenant has no stage at all.
  it('has a stage to offer as soon as the tenant has one', () => {
    // Fails if: anyStage reads a flag the stages no longer carry, or is true for an empty list.
    expect(render({ stages: STAGES }).anyStage()).toBe(true);

    TestBed.resetTestingModule();
    expect(render({ stages: [] }).anyStage()).toBe(false);
  });

  // A link sent before a stage was deleted still names its id: the box holds what the address named, and says a count.
  it('reads a stage the address names but the tenant deleted as a count', () => {
    // Fails if: the address's id is dropped on its way into the box, or the closed box goes blank for an id no stage has.
    const list = render({ stages: STAGES, query: { stage: '77' } });

    const picked = list.filterForm.stageIds().value();
    expect(picked).toEqual([77]);
    expect(list.stagesLabel(picked)).toBe('orderTracking.list.stagesPicked');
  });

  it('says the one stage by its name, and several by their count', () => {
    const list = render({ stages: STAGES });

    expect(list.stagesLabel([5])).toBe('03/11 PUNTA');
    expect(list.stagesLabel([9])).toBe('ESKİ PUNTA');
    expect(list.stagesLabel([0])).toBe('orderTracking.list.withoutStage');
    expect(list.stagesLabel([3, 5, 0])).toBe('orderTracking.list.stagesPicked');
    // An id no stage holds any more (a stage deleted since the link was sent) is counted, not left blank.
    expect(list.stagesLabel([404])).toBe('orderTracking.list.stagesPicked');
  });
});

describe('OrderList — the order-note filter', () => {
  const NOTES = ['TASARIM GÖRSELİ İLETİLECEK', 'BARKOD GÜNCELLENDİ', 'KARGO ÖNCESİ GÖRSEL ATILACAK'];

  const asked = (query: Params) => {
    const getTrackedOrders = vi.fn(() => NEVER);
    render({ api: { getTrackedOrders }, query });
    TestBed.tick();
    return (getTrackedOrders.mock.calls as unknown as [Record<string, unknown>][])[0][0];
  };

  it('asks for the note the address names, and for none with none', () => {
    expect(asked({ orderNote: 'BARKOD GÜNCELLENDİ' })['OrderNote']).toBe('BARKOD GÜNCELLENDİ');

    TestBed.resetTestingModule();
    expect(asked({})['OrderNote']).toBeUndefined();
  });

  it('writes the note into the address', () => {
    render({ query: { orderNote: 'BARKOD GÜNCELLENDİ' } });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
    TestBed.tick();

    const written = (navigate.mock.calls.at(-1)![1] as { queryParams: Record<string, unknown> })
      .queryParams;
    expect(written['orderNote']).toBe('BARKOD GÜNCELLENDİ');
  });

  it('offers the tenant’s ready-made notes in Turkish order', () => {
    const list = render({ orderNotes: NOTES });

    expect(list.orderNoteOptions().map((note) => note.name)).toEqual([
      'BARKOD GÜNCELLENDİ',
      'KARGO ÖNCESİ GÖRSEL ATILACAK',
      'TASARIM GÖRSELİ İLETİLECEK',
    ]);
  });

  // The list may have dropped or renamed the note since the link was sent: the box still shows what the link asks.
  it('keeps a note in the address that the list no longer holds', () => {
    const list = render({ orderNotes: NOTES, query: { orderNote: 'ESKİ NOT' } });

    expect(list.orderNoteOptions().map((note) => note.name)).toContain('ESKİ NOT');
  });
});

describe('OrderList — "Bu müşterinin siparişleri"', () => {
  // Come from the customers page with "Mükerrerler" on, the chip's ✕ shows every order again — not every duplicate.
  it('lets go of the customer and every other filter with it', () => {
    const list = render();
    list.draft.update((draft) => ({
      ...draft,
      customerKey: '+905321112233|ayse yilmaz',
      duplicatesOnly: true,
      city: 'Ankara',
      search: 'nkc',
    }));

    list.showAllOrders();

    expect(list.draft()).toMatchObject({
      customerKey: null,
      duplicatesOnly: null,
      city: null,
      search: '',
    });
  });
});

describe('OrderList — which day the period reads', () => {
  interface Period {
    onPeriodChange(preset: string): void;
    onDateOfChange(dateOf: string): void;
    question(f: Record<string, unknown>): { DateOf?: string; From?: string };
  }
  const periodOf = (list: Internals) => list as unknown as Period;

  // "Bugün, son işleme göre" in the address opens as it was left, and is what the list asks.
  it('reads the day from the address while a period is chosen', () => {
    const list = render({ query: { period: 'today', dateOf: 'LastActivity' } });

    expect(list.draft()).toMatchObject({ period: 'today', dateOf: 'LastActivity' });
    expect(periodOf(list).question(list.draft()).DateOf).toBe('LastActivity');
  });

  // "3 gün önce kargoya verdiklerim": the day the parcel went is a day the period reads, so it is asked as the period's
  // own range — with no filter of its own beside it — and one the address does not know is no day.
  it('reads the day the parcel went like any other', () => {
    const list = render({
      query: { period: 'custom', from: '2026-10-28', to: '2026-10-28', dateOf: 'Shipped' },
    });

    expect(list.draft()).toMatchObject({ period: 'custom', dateOf: 'Shipped' });
    expect(periodOf(list).question(list.draft())).toMatchObject({
      DateOf: 'Shipped',
      From: '2026-10-28',
    });
    TestBed.resetTestingModule();

    expect(render({ query: { period: 'week', dateOf: 'Nonsense' } }).draft()).toMatchObject({
      dateOf: null,
    });
  });

  // "Bu hafta özel tarihi olanlar": the day the customer asked the parcel not to go before reads like the ship day — a
  // range that may lie ahead, asked as the period's own.
  it('reads the special day like any other, a range ahead of today included', () => {
    const list = render({
      query: { period: 'custom', from: '2026-11-02', to: '2026-11-08', dateOf: 'SpecialShipDate' },
    });

    expect(list.draft()).toMatchObject({ period: 'custom', dateOf: 'SpecialShipDate' });
    expect(periodOf(list).question(list.draft())).toMatchObject({
      DateOf: 'SpecialShipDate',
      From: '2026-11-02',
    });
  });

  // With no period the day reads nothing: it is neither kept nor counted on the badge.
  it('lets go of the day with no period, and when the period goes', () => {
    expect(render({ query: { dateOf: 'Added' } }).draft()).toMatchObject({ dateOf: null });
    TestBed.resetTestingModule();

    const list = render({ query: { period: 'week', dateOf: 'Added' } });
    periodOf(list).onPeriodChange('all');
    expect(list.draft()).toMatchObject({ period: null, dateOf: null });
    expect(periodOf(list).question(list.draft()).DateOf).toBeUndefined();
  });

  // The order day is the default, so picking it back is no filter at all.
  it('keeps the order day out of the filter', () => {
    const list = render({ query: { period: 'month', dateOf: 'Added' } });

    periodOf(list).onDateOfChange('Ordered');

    expect(list.draft()).toMatchObject({ period: 'month', dateOf: null });
  });
});

describe('OrderList — the duplicates chip', () => {
  // The chip over the list opens what it counts: the orders that may duplicate another, and nothing else that
  // was filtered before — and pressed again it lets them go.
  it('shows the possible duplicates alone, and a second press lets them go', () => {
    const list = render();
    list.draft.update((draft) => ({ ...draft, city: 'Ankara', search: 'nkc' }));

    list.toggleDuplicates();

    expect(list.draft()).toMatchObject({
      duplicatesOnly: true,
      status: null,
      city: null,
      search: '',
    });

    list.toggleDuplicates();
    expect(list.draft()).toMatchObject({ duplicatesOnly: null });
  });
});

describe('OrderList — the chain, size, figure and plating lists', () => {
  const lists = (): OrderLineChoicesDto => ({
    chainTypes: ['Forse ( İNCE ) Zincir'],
    sizes: ['50 cm', '60 cm'],
    figures: ['KALP', 'NAZAR'],
    platings: ['GOLD', 'ROSE'],
  });

  // The lists are the picked product's: asked again when the product changes — never on a letter typed in the search
  // box or another filter tapped, when the boxes would shrink to the value held while the same lists came again.
  it('are asked for again only when the product changes', () => {
    const getOrderLineChoices = vi.fn(() => of(lists()));
    const list = render({ api: { getOrderLineChoices } });
    TestBed.tick();
    expect(getOrderLineChoices).toHaveBeenCalledTimes(1);

    for (const search of ['n', 'nk', 'nkc']) {
      list.draft.update((draft) => ({ ...draft, search }));
      TestBed.tick();
    }
    list.draft.update((draft) => ({ ...draft, status: 'Open', city: 'Ankara' }));
    TestBed.tick();
    expect(getOrderLineChoices).toHaveBeenCalledTimes(1);
    expect(list.sizeOptions()).toEqual([
      { label: '50 cm', value: '50 cm' },
      { label: '60 cm', value: '60 cm' },
    ]);

    list.draft.update((draft) => ({ ...draft, productId: 7 }));
    TestBed.tick();
    expect(getOrderLineChoices).toHaveBeenCalledTimes(2);
    expect(getOrderLineChoices).toHaveBeenLastCalledWith({ ProductId: 7 }, expect.anything());
  });

  // "?size=60%20%20cm" or "?figure=kalp" typed by hand finds the orders already — the server reads a value in any
  // spacing or case. Once the lists come, the list's own entry stands for it: listed once, shown picked, and the
  // filter left as typed, so the orders are not asked for again.
  it('show a value typed in the address as the list spells it, the filter left as typed', () => {
    const list = render({
      api: { getOrderLineChoices: () => of(lists()) },
      query: { size: '60  cm', figure: 'kalp', chain: ' forse ( ince )  zincir', plating: 'gold' },
    });
    TestBed.tick();

    expect(list.draft()).toMatchObject({
      size: '60  cm',
      figure: 'kalp',
      chainType: ' forse ( ince )  zincir',
      plating: 'gold',
    });
    expect(list.platingOptions()).toEqual([
      { label: 'GOLD', value: 'gold' },
      { label: 'ROSE', value: 'ROSE' },
    ]);
    expect(list.sizeOptions()).toEqual([
      { label: '50 cm', value: '50 cm' },
      { label: '60 cm', value: '60  cm' },
    ]);
    expect(list.figureOptions()).toEqual([
      { label: 'KALP', value: 'kalp' },
      { label: 'NAZAR', value: 'NAZAR' },
    ]);
    expect(list.chainTypeOptions()).toEqual([
      { label: 'Forse ( İNCE ) Zincir', value: ' forse ( ince )  zincir' },
    ]);
  });

  // "Kaplama" is a piece's value like the chain and the figure: read from the address as typed, asked of the server as
  // typed, and one the tenant has not picked is no filter at all.
  it('asks the server for the plating picked, and for none while none is', () => {
    const question = (list: Internals) =>
      (list as unknown as { question(f: Record<string, unknown>): { Plating?: string } }).question(
        list.draft(),
      );

    expect(question(render({ query: { plating: 'gold' } })).Plating).toBe('gold');
    TestBed.resetTestingModule();

    const none = render();
    expect(none.draft()).toMatchObject({ plating: null });
    expect(question(none).Plating).toBeUndefined();
  });

  // The call filter lives in the address as "call=planned", "due" or "called" — and anything else is no filter.
  it.each([
    ['planned', 'Planned'],
    ['due', 'Due'],
    ['called', 'Called'],
    ['never', null],
    ['1', null],
  ])('reads call=%s from the address as the call filter %s', (value, filter) => {
    expect(render({ query: { call: value } }).draft()).toMatchObject({ call: filter });
  });

  // "Arama" offers the calls to make, then the calls made — the words the tenant reads, in this order.
  it('offers the call filter its three choices, the calls to make first', () => {
    expect(render().callOptions()).toEqual([
      { label: 'orderTracking.callFilter.Planned', value: 'Planned' },
      { label: 'orderTracking.callFilter.Due', value: 'Due' },
      { label: 'orderTracking.callFilter.Called', value: 'Called' },
    ]);
  });

  // Turkish letters keep their case pairs, and a mark is a letter: "ınce" is no "İNCE", and "Göz" no "GOZ". A value the
  // list does not hold stays as typed, and its box still shows it.
  it('keep a value the list does not hold as it was typed', () => {
    const list = render({
      api: {
        getOrderLineChoices: () => of({ ...lists(), figures: ['GOZ'], chainTypes: ['İNCE'] }),
      },
      query: { figure: 'Göz', chain: 'ınce' },
    });
    TestBed.tick();

    expect(list.draft()).toMatchObject({ figure: 'Göz', chainType: 'ınce' });
    expect(list.figureOptions()).toEqual([
      { label: 'GOZ', value: 'GOZ' },
      { label: 'Göz', value: 'Göz' },
    ]);
  });
});

const sold = {
  id: 5,
  number: 1005,
  customerName: 'Ayşe Yılmaz',
  status: 'Open',
  kind: 'NewSale',
  channel: 'Whatsapp',
  customerOrderCount: 1,
  district: 'Çankaya',
  city: 'Ankara',
  lines: [],
  duplicates: [{ id: 6, number: 1006, kind: 'NewSale', status: 'Open' }],
} as unknown as TrackedOrderListItemDto;

/**
 * The list on a phone — on a desk with `mobile` off — drawn from its real template with one order that may be a
 * duplicate.
 */
async function renderOnPhone(
  alerts = { count: signal(0) },
  callBacks = { count: signal(0), refresh: vi.fn() },
  items: TrackedOrderListItemDto[] = [sold],
  conflicts: { count: Signal<number>; dhlCount?: Signal<number>; refresh: () => void } = {
    count: signal(0),
    refresh: vi.fn(),
  },
  mobile = true,
  translations: Record<string, string> = {},
) {
  const page = {
    items,
    pageNumber: 1,
    totalPages: 1,
    totalCount: 1,
    hasPreviousPage: false,
    hasNextPage: false,
  } as PaginatedListOfTrackedOrderListItemDto;
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(translations),
      {
        provide: OrderTrackingService,
        useValue: {
          // Answered, not pending: a request left open would keep the fixture from ever settling.
          getOrderTrackingSetup: () => of({ kinds: [], stages: [], status: {} }),
          getTurkeyPlaces: () => of([]),
          getTrackedOrders: () => of(page),
        },
      },
      {
        provide: OrderArrivals,
        useValue: { arrived$: EMPTY, changed$: EMPTY, resynced$: EMPTY, soundOn: signal(false) },
      },
      { provide: OrderDuplicateAlerts, useValue: alerts },
      { provide: OrderCallBackAlerts, useValue: callBacks },
      { provide: OrderConflictAlerts, useValue: { dhlCount: signal(0), ...conflicts } },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
    ],
  });
  // Words given are words read: loaded before the first draw, as the other pages' specs do.
  if (Object.keys(translations).length)
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(OrderList);
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await vi.waitFor(async () => {
    await settle();
    expect(document.querySelector('app-duplicate-icon')).not.toBeNull();
  });
  return {
    list: fixture.componentInstance as unknown as Internals,
    icon: document.querySelector<HTMLElement>('app-duplicate-icon')!,
    settle,
  };
}

describe('OrderList — the duplicates line, drawn', () => {
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  const line = () => document.querySelector<HTMLButtonElement>('[data-testid="duplicates-line"]');

  // Said while there is something to say (the testing translator shows the key, not the number); pressed, it shows only
  // those orders and stays — filled, with a ✕, as the way to let go of them — like the call-backs chip; pressed again
  // it lets them go.
  it('is drawn with the count; pressed it shows them and stays, and pressed again lets them go', async () => {
    const alerts = { count: signal(2) };
    const { list, settle } = await renderOnPhone(alerts);

    expect(line()?.textContent).toContain('orderTracking.duplicate.count');
    expect(line()?.querySelector('.pi-times')).toBeNull();

    line()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ duplicatesOnly: true, status: null });
    expect(line()?.querySelector('.pi-times')).not.toBeNull();

    line()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ duplicatesOnly: null });
    expect(line()?.querySelector('.pi-times')).toBeNull();
  });

  it('is not drawn when no order may duplicate another', async () => {
    await renderOnPhone();

    expect(line()).toBeNull();
  });

  // A conflict is marked on its row, in words — a phone has no hover — so the tenant sees it without opening anything.
  it('marks an order cancelled here that ikas has not cancelled with a chip, and no other', async () => {
    await renderOnPhone(undefined, undefined, [{ ...sold, hasChannelConflict: true }]);
    expect(document.body.textContent).toContain('orderTracking.conflict.chip');

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [{ ...sold, hasChannelConflict: false }]);
    expect(document.body.textContent).not.toContain('orderTracking.conflict.chip');
  });

  // The chip is red once a cancel's parcel has left in ikas — a parcel to stop — and amber while it is only the cancel in
  // ikas still to be made, or a return: its parcel is back, whatever ikas shows.
  it('colours the chip by what the tenant owes: red for a cancel whose parcel has left, amber for a cancel or a return to make', async () => {
    // The whole chip, whichever element PrimeNG puts its colour class on.
    const chip = () =>
      [...document.querySelectorAll('p-tag')].find((tag) =>
        tag.textContent?.includes('orderTracking.conflict.chip'),
      )?.outerHTML;
    const conflict = { ...sold, hasChannelConflict: true };

    await renderOnPhone(undefined, undefined, [
      { ...conflict, status: 'Cancelled', channelStatus: 'Shipped' },
    ]);
    expect(chip()).toContain('p-tag-danger');

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [
      { ...conflict, status: 'Cancelled', channelStatus: 'Open' },
    ]);
    expect(chip()).toContain('p-tag-warn');
    expect(chip()).not.toContain('p-tag-danger');

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [
      { ...conflict, status: 'Returned', channelStatus: 'Delivered' },
    ]);
    expect(chip()).toContain('p-tag-warn');
    expect(chip()).not.toContain('p-tag-danger');
  });

  // A cancelled order DHL still holds a parcel of is another question than one ikas has not closed — its answer is with
  // DHL — so it has a chip of its own, and an order may wear both.
  it('marks a cancelled order that holds a DHL parcel with a chip of its own, apart from ikas’s', async () => {
    const dhlChip = 'orderTracking.dhlConflict.chip';
    const ikasChip = 'orderTracking.conflict.chip';

    await renderOnPhone(undefined, undefined, [{ ...sold, hasDhlConflict: true }]);
    expect(document.body.textContent).toContain(dhlChip);
    expect(document.body.textContent).not.toContain(ikasChip);

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [{ ...sold, hasChannelConflict: true }]);
    expect(document.body.textContent).toContain(ikasChip);
    expect(document.body.textContent).not.toContain(dhlChip);

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [
      { ...sold, hasChannelConflict: true, hasDhlConflict: true },
    ]);
    expect(document.body.textContent).toContain(ikasChip);
    expect(document.body.textContent).toContain(dhlChip);
  });

  // Red while DHL's parcel is still out — a parcel to stop — amber once DHL has brought it back and only the match is left
  // to take off.
  it('colours the DHL chip by DHL’s own step: red while the parcel is out, amber once it is back', async () => {
    const chip = () =>
      [...document.querySelectorAll('p-tag')].find((tag) =>
        tag.textContent?.includes('orderTracking.dhlConflict.chip'),
      )?.outerHTML;
    const held = { ...sold, status: 'Cancelled', hasDhlConflict: true } as TrackedOrderListItemDto;

    await renderOnPhone(undefined, undefined, [{ ...held, carrierStep: 'Undelivered' }]);
    expect(chip()).toContain('p-tag-danger');

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [{ ...held, carrierStep: 'Returned' }]);
    expect(chip()).toContain('p-tag-warn');
    expect(chip()).not.toContain('p-tag-danger');
  });

  // DHL writes "Geri Geliyor" for a parcel still on its way back and for one at home, so the order's head names a returned
  // parcel by its step — a parcel at home must not read as one on the road — and keeps a parcel coming back as DHL wrote it.
  it('names a returned DHL parcel by its step, and one still coming back as DHL wrote it', async () => {
    const translations = {
      'orderTracking.dhl.line': 'DHL: {{text}} · {{day}}',
      'orderTracking.carrierStep.Returned': 'Back home',
    };
    const parcel = {
      ...sold,
      carrierStatusText: 'Geri Geliyor',
      carrierStatusAt: '2026-11-04T08:15:00Z',
    };

    await renderOnPhone(undefined, undefined, [{ ...parcel, carrierStep: 'Returned' }], undefined, true, translations);
    expect(document.body.textContent).toContain('DHL: Back home');
    expect(document.body.textContent).not.toContain('Geri Geliyor');

    TestBed.resetTestingModule();
    await renderOnPhone(undefined, undefined, [{ ...parcel, carrierStep: 'ComingBack' }], undefined, true, translations);
    expect(document.body.textContent).toContain('DHL: Geri Geliyor');
  });

  const conflictsLine = () =>
    document.querySelector<HTMLButtonElement>('[data-testid="conflicts-line"]');
  const dhlConflictsLine = () =>
    document.querySelector<HTMLButtonElement>('[data-testid="dhl-conflicts-line"]');

  // Its own line over the list, with its own number: pressed it shows the DHL conflicts alone — never the ikas ones with
  // them — and stays, filled with a ✕, until a second press lets them go.
  it('says how many cancelled orders DHL still holds a parcel of; pressed it shows them alone, pressed again lets them go', async () => {
    const conflicts = { count: signal(0), dhlCount: signal(3), refresh: vi.fn() };
    const { list, settle } = await renderOnPhone(undefined, undefined, undefined, conflicts);

    expect(dhlConflictsLine()?.textContent).toContain('orderTracking.dhlConflict.count');
    expect(conflictsLine()).toBeNull();
    expect(dhlConflictsLine()?.querySelector('.pi-times')).toBeNull();

    dhlConflictsLine()!.click();
    await settle();
    expect(list.draft()).toMatchObject({
      dhlConflictsOnly: true,
      conflictsOnly: null,
      duplicatesOnly: null,
      status: null,
    });
    expect(dhlConflictsLine()?.querySelector('.pi-times')).not.toBeNull();

    dhlConflictsLine()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ dhlConflictsOnly: null });
    expect(dhlConflictsLine()?.querySelector('.pi-times')).toBeNull();
  });

  it('draws the two conflict lines apart, each with its own number', async () => {
    const conflicts = { count: signal(2), dhlCount: signal(3), refresh: vi.fn() };
    await renderOnPhone(undefined, undefined, undefined, conflicts);

    expect(conflictsLine()?.textContent).toContain('orderTracking.conflict.count');
    expect(dhlConflictsLine()?.textContent).toContain('orderTracking.dhlConflict.count');
  });

  it('draws no DHL line when no cancelled order holds a DHL parcel', async () => {
    await renderOnPhone();

    expect(dhlConflictsLine()).toBeNull();
  });

  // The chip over the list says how many orders are in conflict and opens them alone — none of the earlier filters
  // stay — and stays, filled with a ✕, until a second press lets them go.
  it('says how many orders are in conflict; pressed it shows them and stays, pressed again lets them go', async () => {
    const conflicts = { count: signal(2), refresh: vi.fn() };
    const { list, settle } = await renderOnPhone(undefined, undefined, undefined, conflicts);

    expect(conflictsLine()?.textContent).toContain('orderTracking.conflict.count');
    expect(conflictsLine()?.querySelector('.pi-times')).toBeNull();

    conflictsLine()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ conflictsOnly: true, duplicatesOnly: null, status: null });
    expect(conflictsLine()?.querySelector('.pi-times')).not.toBeNull();

    conflictsLine()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ conflictsOnly: null });
    expect(conflictsLine()?.querySelector('.pi-times')).toBeNull();
  });

  it('is not drawn when no order is in conflict', async () => {
    await renderOnPhone();

    expect(conflictsLine()).toBeNull();
  });

  // A cancel or a reopen made in this tab changes the count at once; the line counts again with the list.
  it('counts the conflicts again whenever the list asks again after a change', async () => {
    const conflicts = { count: signal(0), refresh: vi.fn() };
    const { list } = await renderOnPhone(undefined, undefined, undefined, conflicts);

    (list as unknown as { reloadOrders(): void }).reloadOrders();

    expect(conflicts.refresh).toHaveBeenCalledTimes(1);
  });
});

describe('OrderList — the conflicts filter', () => {
  interface Question {
    question(f: Record<string, unknown>): { ConflictsOnly?: boolean };
  }

  // "Çakışmalar" in the address opens as it was left, and is what the list asks the server — never sent while off.
  it('reads the filter from the address and asks the server for the conflicts alone', () => {
    const list = render({ query: { conflicts: '1' } });

    expect(list.draft()).toMatchObject({ conflictsOnly: true });
    expect((list as unknown as Question).question(list.draft()).ConflictsOnly).toBe(true);

    list.showAllOrders();
    expect(list.draft()).toMatchObject({ conflictsOnly: null });
    expect((list as unknown as Question).question(list.draft()).ConflictsOnly).toBeUndefined();
  });

  // "DHL çakışmaları" is a filter of its own: in the address as `dhlconflicts`, asked of the server as its own parameter —
  // never folded into the ikas one — and never sent while off.
  it('reads the DHL filter from the address and asks the server for it apart from the ikas one', () => {
    interface DhlQuestion {
      question(f: Record<string, unknown>): { ConflictsOnly?: boolean; DhlConflictsOnly?: boolean };
    }
    const list = render({ query: { dhlconflicts: '1' } });
    const asked = () => (list as unknown as DhlQuestion).question(list.draft());

    expect(list.draft()).toMatchObject({ dhlConflictsOnly: true, conflictsOnly: null });
    expect(asked().DhlConflictsOnly).toBe(true);
    expect(asked().ConflictsOnly).toBeUndefined();

    list.showAllOrders();
    expect(list.draft()).toMatchObject({ dhlConflictsOnly: null });
    expect(asked().DhlConflictsOnly).toBeUndefined();
  });
});

describe('OrderList — the call-backs line, drawn', () => {
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  const line = () => document.querySelector<HTMLButtonElement>('[data-testid="call-backs-line"]');

  // The calls to make now, said over the list like the possible duplicates; pressed, it shows only them and stays — as
  // the way to let go of them — and pressed again lets them go.
  it('is drawn with the count; pressed it shows the due ones, and pressed again lets them go', async () => {
    const callBacks = { count: signal(3), refresh: vi.fn() };
    const { list, settle } = await renderOnPhone(undefined, callBacks);

    expect(line()?.textContent).toContain('orderTracking.list.callBackChip');
    expect(line()?.querySelector('.pi-times')).toBeNull();

    line()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ call: 'Due', duplicatesOnly: null });
    expect(line()?.querySelector('.pi-times')).not.toBeNull();

    line()!.click();
    await settle();
    expect(list.draft()).toMatchObject({ call: null });
    expect(line()?.querySelector('.pi-times')).toBeNull();
  });

  it('is not drawn when no call is due', async () => {
    await renderOnPhone();

    expect(line()).toBeNull();
  });

  // A list that changed an order asks the count again with it: a call that closes the day takes the order off at once.
  it('counts again whenever the list asks again after a change', async () => {
    const callBacks = { count: signal(0), refresh: vi.fn() };
    const { list } = await renderOnPhone(undefined, callBacks);

    (list as unknown as { reloadOrders(): void }).reloadOrders();

    expect(callBacks.refresh).toHaveBeenCalledTimes(1);
  });
});

describe('OrderList — a phone row', () => {
  // The panels and the popover place themselves with media queries; jsdom has none.
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  // The row's tap is the order's link stretched under it. The icon is a button, and a button in a link — or a link in a
  // button — is no control a screen reader can name: it sits beside the link, above it, and a tap on it opens only its
  // words.
  it('keeps the duplicate icon out of the row link, and a tap on it opens no order', async () => {
    const { list, icon, settle } = await renderOnPhone();

    expect(icon.parentElement!.closest('a, button')).toBeNull();

    const link = icon.closest('div.relative')!.querySelector<HTMLAnchorElement>(':scope > a')!;
    expect(link).not.toBeNull();
    expect(link.contains(icon)).toBe(false);
    expect(link.getAttribute('href')).toBe('/order-tracking?order=5');

    const tap = new MouseEvent('click', { bubbles: true, cancelable: true });
    icon.querySelector('button')!.dispatchEvent(tap);
    await settle();
    expect(tap.defaultPrevented).toBe(false);
    expect(list.openOrderId()).toBeNull();

    link.click();
    expect(list.openOrderId()).toBe(5);
  });

  // The letters follow the picture ("Görsele göre punta"): the piece is tinted blue, the piece beside it stays plain.
  // The edge is the search's mark and sits on the tint, so a piece both chosen and by picture shows both.
  it('tints a piece whose letters follow the picture, and no other', async () => {
    await renderOnPhone(undefined, undefined, [withPieces()]);

    const tinted = (name: string) =>
      pieceOnPhone(name).classList.contains('bg-accent-info-surface');
    expect(tinted('Kolye 1')).toBe(true);
    expect(tinted('Kolye 2')).toBe(false);
    expect(tinted('Kolye 3')).toBe(true);
    expect(pieceOnPhone('Kolye 3').classList).toContain('border-primary');
    expect(pieceOnPhone('Kolye 1').classList).not.toContain('border-s-4');
    expect(document.querySelector('.border-accent-info')).toBeNull();
  });

  // A deleted stage's name stays on its pieces, grey: the colour the stage had went with it. A piece still standing on a
  // stage wears the colour the tenant gave it.
  it("draws a deleted stage's name as a grey tag, and a stage in its own colour", async () => {
    // Fails if: the piece's tag reads the colour of a stage the piece no longer stands on.
    const order = {
      ...sold,
      lines: [
        {
          ...pieceOf(1, false),
          stageId: null,
          stageName: '03/11 PUNTA',
          stageColor: 'Green',
          stageSetAt: '2026-11-03T09:00:00Z',
        },
        {
          ...pieceOf(2, false),
          stageId: 4,
          stageName: 'P18',
          stageColor: 'Green',
          stageSetAt: '2026-10-18T09:00:00Z',
        },
      ],
    } as unknown as TrackedOrderListItemDto;
    await renderOnPhone(undefined, undefined, [order]);

    const tag = (name: string) =>
      [...document.querySelectorAll('p-tag')].find((chip) => chip.textContent?.includes(name))!;
    expect(tag('03/11 PUNTA').outerHTML).toContain('p-tag-secondary');
    expect(tag('03/11 PUNTA').outerHTML).not.toContain('p-tag-success');
    expect(tag('P18').outerHTML).toContain('p-tag-success');
  });

  // A phone has no column heads to click, so it sorts by a choice of its own; the desk keeps its heads.
  const sortChoice = () => document.querySelector('[aria-label="orderTracking.list.sort.label"]');

  it('draws a choice of sort', async () => {
    await renderOnPhone();
    expect(sortChoice()).not.toBeNull();
  });

  it('draws no choice of sort on a desk, whose column heads sort', async () => {
    await renderOnPhone(undefined, undefined, [withPieces()], undefined, false);
    expect(sortChoice()).toBeNull();
  });

  // The list's own order is newest first; a pick is written to the table as it stands, so "Eski siparişler önce" asks
  // for the oldest and is not turned round to the newest, as a first click on the desk's date head is.
  it('starts on the newest orders, and asks for the order picked as it is', async () => {
    const { list } = await renderOnPhone();
    expect(list.phoneSort()).toBe('orderedAtDesc');

    list.setPhoneSort('orderedAtAsc');
    expect(list.orders.sortField()).toBe('orderedAt');
    expect(list.orders.sortOrder()).toBe(1);
    expect(list.phoneSort()).toBe('orderedAtAsc');

    list.setPhoneSort('customerNameDesc');
    expect(list.orders.sortField()).toBe('customerName');
    expect(list.orders.sortOrder()).toBe(-1);
    expect(list.phoneSort()).toBe('customerNameDesc');
  });
});

/** One piece of the fixture order below: the fields its template reads, and the two that mark it. */
function pieceOf(id: number, fontByImage: boolean, isMatch = false) {
  return {
    id,
    productName: `Kolye ${id}`,
    quantity: 1,
    choices: [],
    personalization: null,
    fontByImage,
    isMatch,
  };
}

/** An order holding three pieces: by the picture, plain, and by the picture and chosen by the search. */
function withPieces(): TrackedOrderListItemDto {
  return {
    ...sold,
    lastActivity: { at: '2026-10-30T10:00:00Z', by: 'Ayşe', kind: 'Created' },
    lines: [pieceOf(1, true), pieceOf(2, false), pieceOf(3, true, true)],
  } as unknown as TrackedOrderListItemDto;
}

/** The box a phone draws one piece in — the element that takes its edge and its tint. */
function pieceOnPhone(name: string): HTMLElement {
  return [...document.querySelectorAll<HTMLElement>('span.items-start')].find((box) =>
    box.textContent?.includes(name),
  )!;
}

describe('OrderList — a desk row, drawn', () => {
  beforeAll(() => {
    Object.defineProperty(document.defaultView, 'matchMedia', {
      writable: true,
      value: (query: string) => ({
        matches: false,
        media: query,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
      }),
    });
  });

  // The whole row takes the blue, not an edge of its first cell; a plain piece's row stays as the table draws it.
  it('tints the whole row of a piece whose letters follow the picture, and no other', async () => {
    await renderOnPhone(undefined, undefined, [withPieces()], undefined, false);

    const row = (name: string) =>
      [...document.querySelectorAll<HTMLElement>('tbody tr')].find((tr) =>
        tr.textContent?.includes(name),
      )!;
    expect(row('Kolye 1').classList).toContain('bg-accent-info-surface');
    expect(row('Kolye 1').classList).toContain('[&>td]:border-accent-info-surface-edge');
    expect(row('Kolye 2').classList).not.toContain('bg-accent-info-surface');
    expect(row('Kolye 2').classList).not.toContain('[&>td]:border-accent-info-surface-edge');
    expect(row('Kolye 3').classList).toContain('bg-accent-info-surface');
    expect(document.querySelector('tbody td.border-l-4')).toBeNull();
  });
});

describe('OrderList — by letters ("Harflerle")', () => {
  interface Letters {
    draft: WritableSignal<Record<string, unknown>>;
    searchIn: WritableSignal<string>;
    scopeOptions: Signal<{ label: string; value: string }[]>;
    lettersMissing: Signal<boolean>;
    exportFn: () => Observable<Blob>;
    selected: WritableSignal<unknown[]>;
  }

  /** What the list last asked for its search: the term and where it looks. */
  const lastSearch = (getTrackedOrders: ReturnType<typeof vi.fn>) => {
    const params = getTrackedOrders.mock.calls.at(-1)![0] as Record<string, unknown>;
    return { term: params['SearchTerm'], scope: params['SearchIn'] };
  };

  /** Types into the box and waits out its debounce. */
  const type = async (list: Letters, search: string) => {
    list.draft.update((draft) => ({ ...draft, search }));
    await vi.advanceTimersByTimeAsync(500);
    TestBed.tick();
  };

  // Taking a letter away by letters asks nothing, and changes nothing the list shows: the pieces ticked on a phone stay
  // ticked, and the address stays on the letters asked, so a second tab opens on the same rows.
  it('keeps the ticks and the address on the letters asked while a second is missing', async () => {
    vi.useFakeTimers();
    try {
      const getTrackedOrders = vi.fn(() => NEVER);
      const list = render({ api: { getTrackedOrders } }) as unknown as Letters;
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate');
      TestBed.tick();
      list.searchIn.set('Letters');
      await type(list, 'em');
      const ticked = [{ order: { id: 1 }, line: { id: 7 } }];
      list.selected.set(ticked);
      const asked = getTrackedOrders.mock.calls.length;

      await type(list, 'e');

      expect(getTrackedOrders).toHaveBeenCalledTimes(asked);
      expect(list.selected()).toEqual(ticked);
      const address = navigate.mock.calls.at(-1)![1]!.queryParams;
      expect(address).toMatchObject({ q: 'em', in: 'Letters' });
    } finally {
      vi.useRealTimers();
    }
  });

  // The term goes out without the spaces around it, in every place the box looks.
  it('sends the term without the spaces around it', async () => {
    vi.useFakeTimers();
    try {
      const getTrackedOrders = vi.fn(() => NEVER);
      const list = render({ api: { getTrackedOrders } }) as unknown as Letters;
      TestBed.tick();

      await type(list, '  nkc  ');
      expect(lastSearch(getTrackedOrders)).toEqual({ term: 'nkc', scope: undefined });

      list.searchIn.set('Letters');
      await type(list, '  ab  ');
      expect(lastSearch(getTrackedOrders)).toEqual({ term: 'ab', scope: 'Letters' });
    } finally {
      vi.useRealTimers();
    }
  });

  // The way to find a letter necklace sits beside what is written, the way it reads it.
  it('is offered beside "Yazı"', () => {
    const list = render() as unknown as Letters;

    expect(list.scopeOptions().map((option) => option.value)).toEqual([
      'Everywhere',
      'Personalization',
      'Letters',
      'Customer',
      'Phone',
      'Number',
    ]);
  });

  // One letter is on nearly every letter necklace: by letters the list is not asked until two are typed, and keeps
  // what it showed meanwhile — the server refuses fewer (`TrackedOrderFilterRules`).
  it('asks only once two letters are typed, and keeps the list it had until then', async () => {
    vi.useFakeTimers();
    try {
      const getTrackedOrders = vi.fn(() => NEVER);
      const list = render({ api: { getTrackedOrders } }) as unknown as Letters;
      TestBed.tick();
      await type(list, 'e');
      expect(lastSearch(getTrackedOrders)).toEqual({ term: 'e', scope: undefined });
      const asked = getTrackedOrders.mock.calls.length;

      list.searchIn.set('Letters');
      TestBed.tick();
      await type(list, 'e 1');
      expect(getTrackedOrders).toHaveBeenCalledTimes(asked);

      await type(list, 'R İ M E');
      expect(lastSearch(getTrackedOrders)).toEqual({ term: 'R İ M E', scope: 'Letters' });

      await type(list, 'R');
      expect(lastSearch(getTrackedOrders)).toEqual({ term: 'R İ M E', scope: 'Letters' });
    } finally {
      vi.useRealTimers();
    }
  });

  // An address holding one letter opens on the whole list, the box and the choice as they were.
  it('opens an address of one letter on the whole list', () => {
    const getTrackedOrders = vi.fn(() => NEVER);
    const list = render({
      api: { getTrackedOrders },
      query: { q: 'e', in: 'Letters' },
    }) as unknown as Letters;
    TestBed.tick();

    expect(list.searchIn()).toBe('Letters');
    expect(list.draft()).toMatchObject({ search: 'e' });
    expect(lastSearch(getTrackedOrders)).toEqual({ term: undefined, scope: undefined });
  });

  // While too few letters are typed the screen says what is missing; in the other places one letter is a search.
  it('says when a second letter is missing', () => {
    const list = render({ query: { q: 'e', in: 'Letters' } }) as unknown as Letters;
    expect(list.lettersMissing()).toBe(true);

    list.draft.update((draft) => ({ ...draft, search: 'em' }));
    expect(list.lettersMissing()).toBe(false);

    list.draft.update((draft) => ({ ...draft, search: 'e' }));
    list.searchIn.set('Personalization');
    expect(list.lettersMissing()).toBe(false);
  });

  // The Excel is what the list shows: one letter is not sent, two are.
  it('sends the Excel the letters once there are two', () => {
    const exportTrackedOrders = vi.fn(() => NEVER);
    const list = render({
      api: { exportTrackedOrders },
      query: { q: 'e', in: 'Letters' },
    }) as unknown as Letters;
    TestBed.tick();

    list.exportFn();
    expect(exportTrackedOrders).toHaveBeenLastCalledWith(
      expect.objectContaining({ SearchTerm: undefined, SearchIn: undefined, Format: 'Excel' }),
    );

    list.draft.update((draft) => ({ ...draft, search: 'em' }));
    list.exportFn();
    expect(exportTrackedOrders).toHaveBeenLastCalledWith(
      expect.objectContaining({ SearchTerm: 'em', SearchIn: 'Letters', Format: 'Excel' }),
    );
  });
});
