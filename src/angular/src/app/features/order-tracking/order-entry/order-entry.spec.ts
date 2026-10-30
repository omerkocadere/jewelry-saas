import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import type { CatalogProductDto, TrackedOrderDetailDto, UserProfileDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { OrderEntry } from './order-entry';

/** The form's own members, which its template reaches and a spec has to as well. */
interface Internals {
  orderForm: FieldTree<{ markUpdated: boolean; orderedAt: Date | null }>;
  onPicked(product: CatalogProductDto): void;
  choiceLists(): { label: string; options: { name: string }[] | null }[][];
}

type Ask = (options: { header: string; message: string }) => Promise<boolean>;

const MARKED = '2026-10-20T10:00:00+03:00';

/** An order as the form reads it — a web one unless said, of one piece the catalogue never knew. */
const detail = (markedUpdatedAt: string | null, isManual = false): TrackedOrderDetailDto =>
  ({
    isManual,
    customerNote: null,
    customerOtherOrders: [],
    addressLine: 'Moda Cd. 5',
    shippingFee: 0,
    order: {
      id: 7,
      number: 1006,
      customerKey: '+905321234567|ayseyilmaz',
      customerName: 'Ayşe Yılmaz',
      phone: '+905321234567',
      city: 'İstanbul',
      district: 'Kadıköy',
      orderedAt: '2026-10-20T10:00:00+03:00',
      specialShipDate: null,
      isUrgent: false,
      paymentMethod: 'CashOnDelivery',
      paymentStatus: null,
      paymentNote: null,
      giftNote: null,
      note: null,
      markedUpdatedAt,
      total: 1000,
      lines: [
        {
          id: 1,
          catalogProductId: null,
          productName: 'Harf Kolye',
          thumbnailUrl: null,
          quantity: 1,
          unitPrice: 1000,
          personalization: 'A',
          choices: [],
          fontByImage: false,
        },
      ],
    },
  }) as unknown as TrackedOrderDetailDto;

async function render(
  held: TrackedOrderDetailDto,
  answer = true,
  api: Partial<Record<keyof OrderTrackingService, unknown>> = {},
  /** The address: an edit of order 7 unless said — `{ query: { repairOf: '7' } }` is a repair of it. */
  route: { id?: string; query?: Record<string, string> } = { id: '7' },
) {
  const update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  const create = vi.fn<(body: unknown) => Observable<number>>(() => of(42));
  const ask = vi.fn<Ask>(() => Promise.resolve(answer));
  // What the form draws is not the question here: only what its save sends, and what it asks first.
  TestBed.overrideComponent(OrderEntry, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: {
            paramMap: convertToParamMap(route.id ? { id: route.id } : {}),
            queryParamMap: convertToParamMap(route.query ?? {}),
          },
        },
      },
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrder: () => of(held),
          getTurkeyPlaces: () => of([]),
          getOrderTrackingSetup: () => of(null),
          getCustomerHistory: () => of({ orderCount: 0, returnCount: 0 }),
          updateTrackedOrder: update,
          createTrackedOrder: create,
          ...api,
        },
      },
      { provide: ConfirmDialogHelper, useValue: { ask } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: NavigationStore, useValue: {} },
    ],
  });
  // A tenant's owner whose plan holds the panel: the panel's setup is read for no one else.
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'owner@tenant.test',
    roles: ['TenantAdmin'],
    tenantId: 7,
    enabledModules: ['OrderTracking'],
  } as unknown as UserProfileDto);
  const fixture = TestBed.createComponent(OrderEntry);
  fixture.detectChanges();
  await fixture.whenStable();
  const component = fixture.componentInstance as unknown as Internals;
  return { form: component.orderForm, component, fixture, update, create, ask };
}

/** What the save sent as the order's mark; undefined when nothing was sent. */
const sentMark = (update: ReturnType<typeof vi.fn>) =>
  (update.mock.calls[0]?.[1] as { markUpdated: boolean } | undefined)?.markUpdated;

describe('OrderEntry — taking the mark off', () => {
  // Off on a marked web order hands it back to ikas, whose next change of it rewrites what the tenant set right: asked
  // on the save, not on every turn of the switch.
  it('asks before a save takes a web order’s mark off, and saves on a yes', async () => {
    const { form, update, ask } = await render(detail(MARKED), true);

    form.markUpdated().value.set(false);
    expect(ask).not.toHaveBeenCalled();
    await submit(form);

    expect(ask).toHaveBeenCalledTimes(1);
    expect(ask.mock.calls[0][0].message).toBe('orderTracking.web.unmarkRewrites');
    expect(sentMark(update)).toBe(false);
  });

  it('sends nothing on a no, and the switch is on again', async () => {
    const { form, update, ask } = await render(detail(MARKED), false);

    form.markUpdated().value.set(false);
    await submit(form);

    expect(ask).toHaveBeenCalledTimes(1);
    expect(update).not.toHaveBeenCalled();
    expect(form.markUpdated().value()).toBe(true);
  });

  it('asks nothing when the mark stays, or on a WhatsApp order', async () => {
    const kept = await render(detail(MARKED));
    await submit(kept.form);
    expect(kept.ask).not.toHaveBeenCalled();
    expect(sentMark(kept.update)).toBe(true);

    TestBed.resetTestingModule();
    const typed = await render(detail(MARKED, true));
    typed.form.markUpdated().value.set(false);
    await submit(typed.form);
    expect(typed.ask).not.toHaveBeenCalled();
    expect(sentMark(typed.update)).toBe(false);
  });
});

/** What the save sent as the moment the order was placed; undefined when nothing was sent. */
const sentOrderedAt = (update: ReturnType<typeof vi.fn>) =>
  (update.mock.calls[0]?.[1] as { orderedAt: string | null } | undefined)?.orderedAt;

describe('OrderEntry — when the order was placed', () => {
  // The field holds the day and the time the customer wrote; an edit opens on the order's own moment.
  it('opens an edit on the order’s own day and time', async () => {
    const { form } = await render(detail(null, true));

    expect(form.orderedAt().value()).toEqual(new Date('2026-10-20T10:00:00+03:00'));
  });

  // Left alone, the order keeps its moment to the second — nothing is sent.
  it('sends nothing while the field is left alone', async () => {
    const { form, update } = await render(detail(null, true));

    await submit(form);

    expect(sentOrderedAt(update)).toBeNull();
  });

  // A chat read later: the day and the hour the customer wrote it, as typed.
  it('sends the day and the time set by hand', async () => {
    const { form, update } = await render(detail(null, true));
    const written = new Date(2026, 9, 19, 21, 45);

    form.orderedAt().value.set(written);
    form.orderedAt().markAsDirty();
    await submit(form);

    expect(sentOrderedAt(update)).toBe(written.toISOString());
  });
});

/** A piece's choices as the form holds them, or as a save sent them: their column, option and value alone. */
const plain = (choices: { field: string; option: string | null; value: string | null }[]) =>
  choices.map(({ field, option, value }) => ({ field, option, value }));

/** What a save sent as the first piece's choices — the first save unless said; an edit or a new order alike. */
const sentChoices = (save: ReturnType<typeof vi.fn>, call = 0) =>
  (
    save.mock.calls[call]?.find(
      (arg: unknown) => !!arg && typeof arg === 'object' && 'lines' in arg,
    ) as { lines: { choices: Parameters<typeof plain>[0] }[] } | undefined
  )?.lines[0].choices;

/** The form's pieces, each with its choices. */
type Pieces = FieldTree<{ lines: { choices: Parameters<typeof plain>[0] }[] }>;

const necklace = {
  id: 9,
  name: 'Çok Charmlı Eş Kolyesi',
  thumbnailUrl: null,
  personalizationPrompt: null,
  price: 990,
  variants: [
    { name: '1. CHARM', values: ['NAZAR', 'GÖZ'] },
    { name: '2. CHARM', values: ['KALP', 'AY'] },
    { name: 'Zincir Çeşidi', values: ['Forse'] },
    { name: 'Hediye Paketi', values: ['Kutulu'] },
  ],
} as unknown as CatalogProductDto;

/** The necklace as the web shop sells it now in platings, too. */
const plated = {
  ...necklace,
  variants: [...necklace.variants, { name: 'Kaplama', values: ['Rose', 'Gold'] }],
} as unknown as CatalogProductDto;

const setupOf = (filed: Record<string, string> = {}) => ({
  mappings: Object.entries({
    '1. CHARM': 'Figure',
    '2. CHARM': 'Figure',
    'Zincir Çeşidi': 'ChainType',
    'Hediye Paketi': 'Ignored',
    Kaplama: 'Plating',
    ...filed,
  }).map(([variantTypeName, field]) => ({ variantTypeName, field })),
  choices: { platingChoices: ['22 K', 'GOLD'], orderNoteChoices: [], paymentNoteChoices: [] },
  kinds: [],
  stages: [],
});

/** A web order of one piece holding `choices` — of `product`, or of one the catalogue never knew. */
const orderOf = (
  choices: TrackedOrderDetailDto['order']['lines'][number]['choices'],
  product: CatalogProductDto | null = necklace,
): TrackedOrderDetailDto => {
  const held = detail(null);
  const [line] = held.order.lines;
  held.order.lines = [
    {
      ...line,
      catalogProductId: product?.id ?? null,
      productName: product?.name ?? line.productName,
      choices,
    },
  ];
  return held;
};

const apiOf = (product: CatalogProductDto = necklace) => ({
  getOrderCatalog: () => of({ items: [product] }),
  getOrderTrackingSetup: () => of(setupOf()),
});

describe('OrderEntry — a necklace with two charms', () => {
  // As ikas sent them: the second charm first, the gift box no column takes, a part no option holds, and a third charm
  // the web shop no longer sells.
  const order = () =>
    orderOf([
      { field: 'Figure', option: '2. CHARM', value: 'KALP' },
      { field: 'Ignored', option: 'Hediye Paketi', value: 'Kutulu' },
      { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', option: null, value: 'TAÇ' },
      { field: 'Figure', option: '3. CHARM', value: 'YILDIZ' },
    ]);
  const api = apiOf();

  // Each charm is a list of its own, holding the charm the piece has under it, in the product's order; the chain and
  // the tenant's platings are lists too, blank.
  it('lays the two charms out under their options, a list for each other column the product has', async () => {
    const { form } = await render(order(), true, api);

    expect(plain((form as unknown as Pieces)().value().lines[0].choices)).toEqual([
      { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', option: '2. CHARM', value: 'KALP' },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: null },
      { field: 'Figure', option: null, value: 'TAÇ' },
      { field: 'Figure', option: '3. CHARM', value: 'YILDIZ' },
    ]);
  });

  // Two lists in a column read under their options, a column's one list under the column; the plating of a product
  // sold in none is picked from the tenant's own list. What has no list of its own is shown as it is, under its option.
  it('labels each list, and shows a choice with no list as it is held', async () => {
    const { component } = await render(order(), true, api);

    expect(component.choiceLists()[0]).toEqual([
      { label: '1. CHARM', options: [{ name: 'NAZAR' }, { name: 'GÖZ' }] },
      { label: '2. CHARM', options: [{ name: 'KALP' }, { name: 'AY' }] },
      { label: 'orderTracking.lineField.ChainType', options: [{ name: 'Forse' }] },
      { label: 'orderTracking.lineField.Plating', options: [{ name: '22 K' }, { name: 'GOLD' }] },
      { label: 'orderTracking.lineField.Figure', options: null },
      { label: '3. CHARM', options: null },
    ]);
  });

  // The web shop has dropped "Halat" from the chain's option since the order: the list still holds it, so the box shows
  // what the piece is, and the tenant can leave it or pick another.
  it('keeps a value the web shop has dropped in its option’s list', async () => {
    const { component } = await render(
      orderOf([{ field: 'ChainType', option: 'Zincir Çeşidi', value: 'Halat' }]),
      true,
      api,
    );

    expect(component.choiceLists()[0][2]).toEqual({
      label: 'orderTracking.lineField.ChainType',
      options: [{ name: 'Forse' }, { name: 'Halat' }],
    });
  });

  // One choice a list, blank ones too, so the server's answer about the second list names the second list. What has no
  // list goes back as it is held, a part with no option with none; the gift box is the web shop's, never sent. Laid
  // out anew, the web order is changed in nothing, so the save does not mark it.
  it('saves one choice a list, in the lists’ order, blank ones as no value', async () => {
    const { form, update } = await render(order(), true, api);

    await submit(form);

    expect(sentMark(update)).toBe(false);
    expect(plain(sentChoices(update)!)).toEqual([
      { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', option: '2. CHARM', value: 'KALP' },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: null },
      { field: 'Figure', option: null, value: 'TAÇ' },
      { field: 'Figure', option: '3. CHARM', value: 'YILDIZ' },
    ]);
  });

  // A repair is a new piece and decides the rest anew: what no list can change would be refused, with nothing on the
  // form to clear it, so it goes once the product is read. The charms in their lists stay.
  it('leaves out of a repair what the piece holds with no list', async () => {
    const { form, create } = await render(order(), true, api, { query: { repairOf: '7' } });

    await submit(form);

    expect(plain(sentChoices(create)!)).toEqual([
      { field: 'Figure', option: '1. CHARM', value: 'NAZAR' },
      { field: 'Figure', option: '2. CHARM', value: 'KALP' },
      { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
      { field: 'Plating', option: null, value: null },
    ]);
  });

  // The owner files the chain's option under Boy / ölçü in another tab while the form is open; the server moves the
  // stored choices with it. Back on the form, the chain is a size, and goes back as one.
  it('follows the owner filing an option under another column while the form is open', async () => {
    let setup = setupOf();
    const { form, fixture, update } = await render(
      orderOf([{ field: 'ChainType', option: 'Zincir Çeşidi', value: 'Forse' }]),
      true,
      { ...api, getOrderTrackingSetup: () => of(setup) },
    );

    setup = setupOf({ 'Zincir Çeşidi': 'Size' });
    TestBed.inject(OrderTrackingLookups).reloadSetup();
    fixture.detectChanges();
    await fixture.whenStable();
    await submit(form);

    expect(plain(sentChoices(update)!).filter((c) => c.value)).toEqual([
      { field: 'Size', option: 'Zincir Çeşidi', value: 'Forse' },
    ]);
  });

  // A new piece starts on GOLD (Ünal Bey): from the tenant's own list when the web shop sells the product in no plating,
  // else from the web shop's option, written its way.
  it('starts a picked piece on GOLD, in the list it is picked from', async () => {
    const { form, component, fixture } = await render(order(), true, api);

    component.onPicked(necklace);
    component.onPicked({
      ...necklace,
      id: 10,
      variants: [{ name: 'Kaplama', values: ['Rose', 'Gold'] }],
    } as unknown as CatalogProductDto);
    fixture.detectChanges();
    await fixture.whenStable();

    const [, fromTenant, fromWeb] = (form as unknown as Pieces)().value().lines;
    expect(plain(fromTenant.choices).filter((c) => c.field === 'Plating')).toEqual([
      { field: 'Plating', option: null, value: 'GOLD' },
    ]);
    expect(plain(fromWeb.choices)).toEqual([
      { field: 'Plating', option: 'Kaplama', value: 'Gold' },
    ]);
  });

  // A new piece holds nothing on the server: its GOLD from the tenant's list, moved into the web shop's plating box when
  // the owner files that option in another tab, goes under the box's option — sent under none, the server would refuse
  // a value the box shows picked, and picking it again would send the same.
  it('sends a new piece’s plating under the box it shows in, after the filing changed', async () => {
    let setup = setupOf({ Kaplama: 'Ignored' });
    const { form, component, fixture, update } = await render(order(), true, {
      ...api,
      getOrderTrackingSetup: () => of(setup),
    });
    component.onPicked({
      ...plated,
      id: 10,
      variants: [{ name: 'Kaplama', values: ['Rose', 'GOLD'] }],
    } as unknown as CatalogProductDto);

    setup = setupOf();
    TestBed.inject(OrderTrackingLookups).reloadSetup();
    fixture.detectChanges();
    await fixture.whenStable();
    await submit(form);

    const sent = update.mock.calls[0][1] as { lines: { choices: Parameters<typeof plain>[0] }[] };
    expect(plain(sent.lines[1].choices)).toEqual([
      { field: 'Plating', option: 'Kaplama', value: 'GOLD' },
    ]);
  });
});

describe('OrderEntry — a piece’s one plating', () => {
  // Wherever the piece's plating came from, it shows in the one plating box. Left alone it goes back under its own
  // option, so the server keeps it; a pick replaces it, under the box's list's option — none for the tenant's own.
  it.each([
    {
      when: 'a web piece the catalogue never knew',
      order: orderOf([{ field: 'Plating', option: 'Kaplama', value: 'Gold' }], null),
      api: { getOrderTrackingSetup: () => of(setupOf()) },
      held: { field: 'Plating', option: 'Kaplama', value: 'Gold' },
      pick: '22 K',
      picked: { field: 'Plating', option: null, value: '22 K' },
    },
    {
      when: 'a piece whose product the web shop no longer sells in platings',
      order: orderOf([{ field: 'Plating', option: 'Kaplama', value: 'Gold' }]),
      api: apiOf(necklace),
      held: { field: 'Plating', option: 'Kaplama', value: 'Gold' },
      pick: '22 K',
      picked: { field: 'Plating', option: null, value: '22 K' },
    },
    {
      when: 'a piece plated from the tenant’s list whose product the web shop now sells in platings',
      order: orderOf([{ field: 'Plating', option: null, value: 'GOLD' }], plated),
      api: apiOf(plated),
      held: { field: 'Plating', option: null, value: 'GOLD' },
      pick: 'Rose',
      picked: { field: 'Plating', option: 'Kaplama', value: 'Rose' },
    },
  ] as const)('$when: one box, kept as held, replaced by a pick', async (c) => {
    const { form, component, update } = await render(c.order, true, c.api);
    const pieces = form as unknown as Pieces;
    const box = plain(pieces().value().lines[0].choices).findIndex((s) => s.field === 'Plating');

    expect(
      plain(pieces().value().lines[0].choices)
        .filter((s) => s.field === 'Plating')
        .map((s) => s.value),
    ).toEqual([c.held.value]);
    expect(component.choiceLists()[0][box].options).toContainEqual({ name: c.held.value });
    expect(component.choiceLists()[0][box].options).toContainEqual({ name: c.pick });

    await submit(form);
    pieces.lines[0].choices[box].value().value.set(c.pick);
    await submit(form);

    const platings = (call: number) =>
      plain(sentChoices(update, call)!).filter((s) => s.field === 'Plating');
    expect(platings(0)).toEqual([c.held]);
    expect(platings(1)).toEqual([c.picked]);
  });
});

describe('OrderEntry — a repair’s lists', () => {
  // A repair is a new piece: the server checks every choice of it as a new pick. A list keeps only a value it offers,
  // under its own option, so the first save is not refused on a box that looks right; the tenant picks the rest anew.
  it.each([
    {
      when: 'a plating under an option the product is no longer sold in, the tenant’s list lacking it',
      order: orderOf([{ field: 'Plating', option: 'Kaplama', value: 'Gold' }]),
      api: apiOf(necklace),
      sent: { field: 'Plating', option: null, value: null },
    },
    {
      when: 'a plating under an option the product is no longer sold in, the tenant’s list holding it',
      order: orderOf([{ field: 'Plating', option: 'Kaplama', value: 'GOLD' }]),
      api: apiOf(necklace),
      sent: { field: 'Plating', option: null, value: 'GOLD' },
    },
    {
      when: 'a plating from the tenant’s list, the product now sold in platings without it',
      order: orderOf([{ field: 'Plating', option: null, value: 'GOLD' }], plated),
      api: apiOf(plated),
      sent: { field: 'Plating', option: 'Kaplama', value: null },
    },
    {
      when: 'a chain the web shop has dropped from its option',
      order: orderOf([{ field: 'ChainType', option: 'Zincir Çeşidi', value: 'Halat' }]),
      api: apiOf(necklace),
      sent: { field: 'ChainType', option: 'Zincir Çeşidi', value: null },
    },
  ] as const)('$when: sends only what its list offers', async (c) => {
    const { form, create } = await render(c.order, true, c.api, { query: { repairOf: '7' } });

    await submit(form);

    expect(plain(sentChoices(create)!).filter((s) => s.field === c.sent.field)).toEqual([c.sent]);
  });
});
