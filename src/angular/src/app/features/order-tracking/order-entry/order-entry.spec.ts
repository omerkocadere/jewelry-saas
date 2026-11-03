import { NO_ERRORS_SCHEMA, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import type {
  CatalogProductDto,
  OrderPaymentMethod,
  TrackedOrderDetailDto,
  UserProfileDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CustomerDrawer } from '../customer-drawer/customer-drawer';
import { OrderDetail } from '../order-detail/order-detail';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { OrderEntry } from './order-entry';
import { ProductPicker } from './product-picker/product-picker';

/** The form's own members, which its template reaches and a spec has to as well. */
interface Internals {
  orderForm: FieldTree<{
    markUpdated: boolean;
    orderedAt: Date | null;
    total: number | null;
    paymentMethod: OrderPaymentMethod | null;
    remainingCollection: number | null;
    lines: { unitPrice: number | null }[];
  }>;
  onPicked(product: CatalogProductDto): void;
  choiceLists(): { label: string; options: { name: string }[] | null }[][];
  heading(): string;
  subheading(): string | undefined;
  amountKept(): boolean;
  piecesTotal(): number;
  showsRemaining(): boolean;
  onPaymentMethodChange(): void;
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
  /** What the translator says, where a spec reads the words and not the keys. */
  translations: Record<string, string> = {},
) {
  const update = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  const create = vi.fn<(body: unknown) => Observable<number>>(() => of(42));
  const ask = vi.fn<Ask>(() => Promise.resolve(answer));
  // What the form draws is not the question here: only what its save sends, and what it asks first.
  TestBed.overrideComponent(OrderEntry, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(translations),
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
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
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
  dhl: { on: false, lastRefusedShipDay: '', matchWindowDays: 3 },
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

describe('OrderEntry — which order is being changed', () => {
  const words = {
    'orderTracking.entry.newTitle': 'Yeni sipariş',
    'orderTracking.entry.editTitle': 'Siparişi güncelle',
    'orderTracking.entry.editTitleOf': 'Sipariş #{{number}} güncelle',
    'orderTracking.entry.subtitle': 'WhatsApp’tan gelen siparişi girin',
    'orderTracking.channel.Web': 'Web',
    'orderTracking.channel.WhatsApp': 'WhatsApp',
  };

  /** The order as read, from the channel it came by. */
  const from = (
    channel: 'Web' | 'WhatsApp',
    externalOrderNumber: string | null,
  ): TrackedOrderDetailDto => {
    const read = detail(null, channel === 'WhatsApp');
    return { ...read, order: { ...read.order, channel, externalOrderNumber } };
  };

  // The form holds no number of its own: the heading says which order it is, and who it is for.
  it('names a web order by its number, its customer and the web shop’s own number', async () => {
    const { component } = await render(from('Web', '2706'), true, {}, { id: '7' }, words);

    expect(component.heading()).toBe('Sipariş #1006 güncelle');
    expect(component.subheading()).toBe('Ayşe Yılmaz · Web 2706');
  });

  it('names a WhatsApp order by its number, its customer and its channel', async () => {
    const { component } = await render(from('WhatsApp', null), true, {}, { id: '7' }, words);

    expect(component.heading()).toBe('Sipariş #1006 güncelle');
    expect(component.subheading()).toBe('Ayşe Yılmaz · WhatsApp');
  });

  it('keeps the new order’s words on a new order', async () => {
    const { component } = await render(from('Web', null), true, {}, {}, words);

    expect(component.heading()).toBe('Yeni sipariş');
    expect(component.subheading()).toBe('WhatsApp’tan gelen siparişi girin');
  });
});

describe('OrderEntry — a piece’s price', () => {
  // The web shop's figure is the order's amount, typed whole; the piece's own price is the tenant's to set right as well,
  // and what the server stores and marks (`TrackedOrder.Edit`).
  it('is sent as set by hand on a web order', async () => {
    const { component, form, update } = await render(detail(MARKED));

    form.lines[0].unitPrice().value.set(1500);
    await submit(form);

    expect(component.orderForm.lines[0].unitPrice().value()).toBe(1500);
    const sent = update.mock.calls[0][1] as { lines: { unitPrice: number }[] };
    expect(sent.lines[0].unitPrice).toBe(1500);
  });

  // The web shop's figure carries a discount no piece price does, so the amount does not follow the pieces: the form says
  // so while the pieces differ from what was read and the amount is still ikas's figure, and what they now come to.
  it('says a web order’s amount did not follow its pieces, until the amount is set too', async () => {
    const { component, form } = await render(detail(MARKED));
    expect(component.amountKept()).toBe(false);

    form.lines[0].unitPrice().value.set(1500);
    expect(component.amountKept()).toBe(true);
    expect(component.piecesTotal()).toBe(1500);

    form.total().value.set(1500);
    expect(component.amountKept()).toBe(false);
  });

  it('says nothing on a WhatsApp order, whose total is its pieces', async () => {
    const { component, form } = await render(detail(null, true));

    form.lines[0].unitPrice().value.set(1500);

    expect(component.amountKept()).toBe(false);
  });

  it('says it under the amount, in words', async () => {
    const { fixture } = await renderDrawn(detail(null));
    const entry = fixture.componentInstance as unknown as Internals;
    expect(document.body.textContent).not.toContain('orderTracking.web.amountKept');

    entry.orderForm.lines[0].unitPrice().value.set(1500);
    fixture.detectChanges();

    expect(document.body.textContent).toContain('orderTracking.web.amountKept');
  });

  it('has its box on a web order’s piece, as on a WhatsApp order’s', async () => {
    const web = await renderDrawn(detail(null));
    expect(document.getElementById('ot-price-0')).not.toBeNull();
    web.fixture.destroy();

    TestBed.resetTestingModule();
    await renderDrawn(detail(null, true));
    expect(document.getElementById('ot-price-0')).not.toBeNull();
  });
});

/**
 * The form from its real template, with the three drawers it opens left out: one web order, or a WhatsApp one with
 * `isManual`. The panels place themselves with media queries, which jsdom has none of.
 */
async function renderDrawn(held: TrackedOrderDetailDto) {
  Object.defineProperty(document.defaultView, 'matchMedia', {
    writable: true,
    value: (query: string) => ({
      matches: false,
      media: query,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
    }),
  });
  TestBed.overrideComponent(OrderEntry, {
    remove: { imports: [ProductPicker, CustomerDrawer, OrderDetail] },
    add: { schemas: [NO_ERRORS_SCHEMA] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: ActivatedRoute,
        useValue: {
          snapshot: {
            paramMap: convertToParamMap({ id: '7' }),
            queryParamMap: convertToParamMap({}),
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
        },
      },
      { provide: ConfirmDialogHelper, useValue: { ask: vi.fn() } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  });
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'owner@tenant.test',
    roles: ['TenantAdmin'],
    tenantId: 7,
    enabledModules: ['OrderTracking'],
  } as unknown as UserProfileDto);
  const fixture = TestBed.createComponent(OrderEntry);
  await vi.waitFor(async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(document.getElementById('ot-qty-0')).not.toBeNull();
  });
  return { fixture };
}

describe('OrderEntry — Kalan tahsilat', () => {
  /** A bank-transfer order of one piece at 1.000 ₺ — a WhatsApp one unless `web` — with `remaining` left to collect. */
  const transfer = (web = false, remaining: number | null = null): TrackedOrderDetailDto => {
    const held = detail(null, !web);
    held.order.paymentMethod = 'BankTransfer';
    held.remainingCollection = remaining;
    return held;
  };
  const dhl = (on: boolean) => ({
    getOrderTrackingSetup: () =>
      of({ ...setupOf(), dhl: { on, lastRefusedShipDay: '', matchWindowDays: 3 } }),
  });
  const sentRemaining = (update: ReturnType<typeof vi.fn>) =>
    (update.mock.calls[0]?.[1] as { remainingCollection: number | null } | undefined)
      ?.remainingCollection;

  it('shows Kalan tahsilat only for a bank-transfer WhatsApp order while DHL is on', async () => {
    const { component, form } = await render(detail(null, true), true, dhl(true));
    expect(component.showsRemaining()).toBe(false);

    form.paymentMethod().value.set('BankTransfer');
    expect(component.showsRemaining()).toBe(true);

    TestBed.resetTestingModule();
    const web = await render(transfer(true), true, dhl(true));
    expect(web.component.showsRemaining()).toBe(false);

    TestBed.resetTestingModule();
    const off = await render(transfer(), true, dhl(false));
    expect(off.component.showsRemaining()).toBe(false);
  });

  it('sends remainingCollection 0 by default', async () => {
    const { form, update } = await render(transfer(), true, dhl(true));

    await submit(form);

    expect(sentRemaining(update)).toBe(0);
  });

  it('sends what was typed, and keeps what the order holds', async () => {
    const typed = await render(transfer(), true, dhl(true));
    typed.form.remainingCollection().value.set(400);
    await submit(typed.form);
    expect(sentRemaining(typed.update)).toBe(400);

    TestBed.resetTestingModule();
    const held = await render(transfer(false, 250), true, dhl(true));
    await submit(held.form);
    expect(sentRemaining(held.update)).toBe(250);
  });

  it('sends none for an order that is not a WhatsApp bank transfer', async () => {
    const cash = await render(detail(null, true), true, dhl(true));
    cash.form.remainingCollection().value.set(400);
    await submit(cash.form);
    expect(sentRemaining(cash.update)).toBeNull();

    TestBed.resetTestingModule();
    const web = await render(transfer(true), true, dhl(true));
    await submit(web.form);
    expect(sentRemaining(web.update)).toBeNull();
  });

  it('starts over at 0 when the method is changed to bank transfer', async () => {
    const { component, form } = await render(detail(null, true), true, dhl(true));
    form.remainingCollection().value.set(400);

    component.onPaymentMethodChange();

    expect(form.remainingCollection().value()).toBe(0);
  });

  // A box that is not drawn can never block the save: a figure left in it, over the total, is no one's to correct.
  it('is not held to its limits while its box is hidden', async () => {
    const { form, update } = await render(detail(null, true), true, dhl(true));
    form.remainingCollection().value.set(5000);
    expect(form.remainingCollection().errors()).toHaveLength(0);

    await submit(form);

    expect(update).toHaveBeenCalledTimes(1);
    expect(sentRemaining(update)).toBeNull();

    TestBed.resetTestingModule();
    const off = await render(transfer(), true, dhl(false));
    off.form.remainingCollection().value.set(-5);
    await submit(off.form);
    expect(off.update).toHaveBeenCalledTimes(1);
  });

  it('refuses a figure over the total, or under nothing, or none', async () => {
    const { form, update } = await render(transfer(), true, dhl(true));

    form.remainingCollection().value.set(1000.01);
    await submit(form);
    expect(form.remainingCollection().errors()).not.toHaveLength(0);
    expect(update).not.toHaveBeenCalled();

    form.remainingCollection().value.set(-1);
    expect(form.remainingCollection().errors()).not.toHaveLength(0);

    form.remainingCollection().value.set(1000);
    expect(form.remainingCollection().errors()).toHaveLength(0);

    form.remainingCollection().markAsTouched();
    form.remainingCollection().value.set(null);
    expect(form.remainingCollection().errors()).not.toHaveLength(0);
  });
});
