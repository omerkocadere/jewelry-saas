import { Component, input, model, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import type {
  DhlCountsDto,
  DhlParcelListItemDto,
  DhlSuggestionDto,
  DhlUploadDto,
  DismissDhlParcelsCommand,
  GetDhlParcelsParams,
  PaginatedListOfDhlParcelListItemDto,
  PaginatedListOfDhlUploadDto,
  RestoreDhlParcelsCommand,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, Subject, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderDetail } from '../order-detail/order-detail';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { DhlGuide } from './dhl-guide';
import { DhlMatchSheet } from './dhl-match-sheet';
import { DhlParcels } from './dhl-parcels';
import { DhlUploadJournal } from './dhl-upload-journal';

// The sheet, the guide, the order drawer and the journal are their own business: here they stand in by selector.
@Component({ selector: 'app-dhl-match-sheet', template: '' })
class SheetStub {
  readonly visible = model(false);
  readonly parcel = input<unknown>();
  readonly tied = output();
}

@Component({ selector: 'app-dhl-guide', template: '' })
class GuideStub {}

@Component({ selector: 'app-order-detail', template: '' })
class OrderDetailStub {
  readonly orderId = model<number | null>(null);
  readonly stages = input<unknown>();
  readonly noteChoices = input<unknown>();
  readonly changed = output();
}

@Component({ selector: 'app-dhl-upload-journal', template: 'the journal' })
class JournalStub {
  reload(): void {
    /* a stand-in */
  }
}

// jsdom has no `ResizeObserver`, which the desk table's fit to the screen (`ViewportFit`) asks for. Nothing here is
// ever resized, so one that never reports is the whole of it.
vi.stubGlobal(
  'ResizeObserver',
  class {
    readonly observe = vi.fn();
    readonly unobserve = vi.fn();
    readonly disconnect = vi.fn();
  },
);

const upload = (over: Partial<DhlUploadDto> = {}): DhlUploadDto => ({
  id: 1,
  // The moment the reader's own clock reads 3 Nov 18:21, whatever zone the run is in (CI runs in UTC).
  uploadedAt: new Date(2026, 10, 3, 18, 21).toISOString(),
  uploadedBy: 'Ünal',
  fileName: 'rapor.xls',
  rows: 1800,
  tied: 0,
  updated: 452,
  waiting: 571,
  dismissed: 0,
  skipped: 0,
  unreadable: 0,
  unreadRows: [],
  lastRefusedShipDay: '2026-10-15',
  rangeFrom: '2026-10-01',
  rangeTo: '2026-11-02',
  ...over,
});

const best = (name: DhlSuggestionDto['name']): DhlSuggestionDto => ({
  orders: [
    {
      id: 77,
      number: 1372,
      customerName: 'Hande Karaca',
      city: 'Gaziantep',
      orderedOn: '2026-10-28',
      channel: 'WhatsApp',
      paymentMethod: 'CashOnDelivery',
      expectedDoorAmount: 2000,
      total: 2000,
      shippedByHand: true,
    },
  ],
  name,
  cityAgrees: true,
  amountAgrees: true,
  rivals: 0,
  ordersAmount: 2000,
});

const parcel = (over: Partial<DhlParcelListItemDto> = {}): DhlParcelListItemDto => ({
  id: 9,
  trackingNumber: '100000007044',
  shippedOn: '2026-10-31',
  recipientName: 'HANDE KARACA',
  city: 'GAZİANTEP',
  doorAmount: 2000,
  step: 'OutForDelivery',
  statusText: 'Alıcı Adresine Yönlendirildi',
  orders: [],
  waitReason: 'NoOrder',
  waitOrderNumber: null,
  best: best('Same'),
  doorGap: null,
  ...over,
});

const page = <T>(items: T[]) => ({
  items,
  pageNumber: 1,
  pageSize: 25,
  totalPages: 1,
  totalCount: items.length,
  hasPreviousPage: false,
  hasNextPage: false,
});

const translations = {
  'orderTracking.carrierStep.Returned': 'Back home',
  'orderTracking.dhl.tab.waiting': 'Waiting',
  'orderTracking.dhl.tab.tied': 'Tied',
  'orderTracking.dhl.tab.dismissed': 'Set aside',
  'orderTracking.dhl.tab.uploads': 'Uploads',
  'orderTracking.dhl.last.at': 'Last upload',
  'orderTracking.dhl.last.by': 'Uploaded by',
  'orderTracking.dhl.last.range': 'Report range',
  'orderTracking.dhl.chip.skipped': '{{count}} rows {{day}} and before — not read',
};

@Component({ template: '' })
class Blank {}

async function render({
  items = [parcel()],
  counts = { waiting: 571, tied: 452, uploads: 4 } as DhlCountsDto,
  last = upload() as DhlUploadDto | null,
  url = '/order-tracking/parcels',
  importDhlExport = vi.fn<(body: { file: Blob }) => Observable<DhlUploadDto>>(() => of(upload())),
  /** What the person answers when asked "are you sure". */
  confirms = true,
} = {}) {
  const getDhlParcels = vi.fn<
    (params: GetDhlParcelsParams) => Observable<PaginatedListOfDhlParcelListItemDto>
  >(() => of(page(items)));
  const getDhlCounts = vi.fn(() => of(counts));
  const getLastDhlUpload = vi.fn(() => of(last));
  const getDhlUploads = vi.fn(() => of(page([]) as PaginatedListOfDhlUploadDto));
  const tieDhlParcel = vi.fn(() => of(undefined));
  // The count the server answers: what a bulk changed — the rows named, else what the list showed.
  const dismissDhlParcels = vi.fn((body: DismissDhlParcelsCommand) =>
    of(body.parcelIds?.length ?? items.length),
  );
  const restoreDhlParcels = vi.fn((body: RestoreDhlParcelsCommand) =>
    of(body.parcelIds?.length ?? items.length),
  );
  const ask = vi.fn(() => Promise.resolve(confirms));
  const toast = { success: vi.fn(), warn: vi.fn() };
  TestBed.overrideComponent(DhlParcels, {
    remove: { imports: [DhlMatchSheet, DhlGuide, OrderDetail, DhlUploadJournal] },
    add: { imports: [SheetStub, GuideStub, OrderDetailStub, JournalStub] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([
        { path: 'order-tracking', component: Blank },
        { path: 'order-tracking/parcels', component: Blank },
      ]),
      provideTranslocoTesting(translations),
      {
        provide: OrderTrackingService,
        useValue: {
          getDhlParcels,
          getDhlCounts,
          getLastDhlUpload,
          getDhlUploads,
          importDhlExport,
          tieDhlParcel,
          dismissDhlParcels,
          restoreDhlParcels,
        },
      },
      { provide: OrderTrackingLookups, useValue: { setup: signal(undefined), places: signal([]) } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
      { provide: ToastHelper, useValue: toast },
      { provide: ConfirmDialogHelper, useValue: { confirmRemove: vi.fn(), ask } },
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const router = TestBed.inject(Router);
  await router.navigateByUrl(url);
  const fixture = TestBed.createComponent(DhlParcels);
  const host = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await vi.waitFor(async () => {
    await settle();
    expect(getDhlCounts).toHaveBeenCalled();
    expect(host.textContent).toContain('Waiting 571');
  });

  /** A button by the words it shows. */
  // A label can open another ("…dismiss" and "…dismissAll"): the button that says exactly that comes first.
  const button = (words: string) => {
    const all = [...host.querySelectorAll<HTMLButtonElement>('button')];
    return (
      all.find((b) => b.textContent?.trim() === words) ??
      all.find((b) => b.textContent?.includes(words))
    );
  };
  /** Picks a file in the hidden input, as the browser does after "DHL Excel yükle". */
  const pick = (file: File) => {
    const input = host.querySelector<HTMLInputElement>('input[type="file"]')!;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
  };
  const lastAsk = () => getDhlParcels.mock.calls.at(-1)?.[0];
  return {
    host,
    settle,
    button,
    pick,
    lastAsk,
    router,
    toast,
    getDhlParcels,
    getDhlCounts,
    tieDhlParcel,
    dismissDhlParcels,
    restoreDhlParcels,
    ask,
  };
}

describe('DhlParcels', () => {
  // The tabs say where the tenant's parcels stand — every upload's, whatever the filter shows — and the tags over
  // them say what the last upload did; nothing is said twice.
  it('counts the waiting and the tied parcels in the tabs, and tells of the last upload', async () => {
    const { host } = await render();

    expect(host.textContent).toContain('Waiting 571');
    expect(host.textContent).toContain('Tied 452');
    expect(host.querySelector('[data-testid="dhl-last-upload"] button')).toBeNull();
    // Each fact under its own name on one row, with nothing between them: when, who, and the days the report covered.
    const row = host.querySelector('[data-testid="dhl-last-upload"]')!;
    const facts = [...row.querySelectorAll('dl > div')].map((fact) => [
      fact.querySelector('dt')!.textContent,
      fact.querySelector('dd')!.textContent,
    ]);
    expect(facts).toEqual([
      ['Last upload', '3 Nov 18:21'],
      ['Uploaded by', 'Ünal'],
      ['Report range', '1 Oct – 2 Nov'],
    ]);
    expect(row.textContent).not.toContain('·');
  });

  it('leaves out of the last upload’s line what it does not know', async () => {
    const { host } = await render({ last: upload({ uploadedBy: '', rangeFrom: null, rangeTo: null }) });

    const line = host.querySelector('[data-testid="dhl-last-upload"]')!.textContent!;
    expect(line).toContain('Last upload');
    expect(line).not.toContain('Uploaded by');
    expect(line).not.toContain('Report range');
  });

  it('writes a parcel’s whole tracking number, not its end', async () => {
    const { host } = await render({ items: [parcel()] });

    expect(host.textContent).toContain('100000007044');
    expect(host.textContent).not.toContain('…7044');
  });

  it('warns of the rows before the cutoff only when the last upload skipped some', async () => {
    const quiet = await render({ last: upload({ skipped: 0 }) });
    expect(quiet.host.textContent).not.toContain('not read');
    TestBed.resetTestingModule();

    const { host } = await render({ last: upload({ skipped: 777 }) });
    expect(host.textContent).toContain('777 rows 15 Oct and before — not read');
  });

  it('opens the tied list from its tab, and keeps the tab in the address', async () => {
    const { host, settle, lastAsk, router } = await render();

    [...host.querySelectorAll<HTMLElement>('p-selectbutton [role="button"], p-selectbutton button')]
      .find((tab) => tab.textContent?.includes('Tied 452'))!
      .click();

    await vi.waitFor(async () => {
      await settle();
      expect(lastAsk()?.Waiting).toBe(false);
      expect(router.url).toBe('/order-tracking/parcels?tab=tied');
    });
  });

  it('opens on the journal the address names, and asks no parcel for it', async () => {
    const { host, getDhlParcels } = await render({ url: '/order-tracking/parcels?tab=uploads' });

    expect(host.textContent).toContain('the journal');
    expect(getDhlParcels).not.toHaveBeenCalled();
  });

  it('asks the list what the address filters', async () => {
    const { lastAsk } = await render({
      url: '/order-tracking/parcels?q=mert&door=no&why=UntiedByHand&city=Mu%C4%9Fla',
    });

    expect(lastAsk()).toMatchObject({
      Waiting: true,
      SearchTerm: 'mert',
      HasDoorAmount: false,
      WaitReasons: ['UntiedByHand'],
      City: 'Muğla',
    });
  });

  // The DHL box takes several steps at once ("who do I call today"): all of them reach the server, and a link written when
  // it took one still opens.
  it('asks the list for every DHL step the address names', async () => {
    const several = await render({ url: '/order-tracking/parcels?step=Undelivered,ComingBack' });
    expect(several.lastAsk()).toMatchObject({ Steps: ['Undelivered', 'ComingBack'] });
    TestBed.resetTestingModule();

    const one = await render({ url: '/order-tracking/parcels?step=Undelivered' });
    expect(one.lastAsk()).toMatchObject({ Steps: ['Undelivered'] });
  });

  // DHL's sentence for a parcel at home is the one for a parcel still coming back — "Geri Geliyor" — so the tag names the
  // returned one by its step, and keeps DHL's own words on hover.
  it('names a returned parcel by its step, and one still coming back as DHL wrote it', async () => {
    const tied = { waitReason: null, best: null, statusText: 'Geri Geliyor' } as const;
    const { host } = await render({
      url: '/order-tracking/parcels?tab=tied',
      items: [
        parcel({ ...tied, id: 1, step: 'Returned' }),
        parcel({ ...tied, id: 2, trackingNumber: '100000007045', step: 'ComingBack' }),
      ],
    });

    const tags = [...host.querySelectorAll('tbody p-tag[title]')];
    expect(tags.map((tag) => tag.textContent?.trim())).toEqual(['Back home', 'Geri Geliyor']);
    expect(tags[0]!.getAttribute('title')).toBe('Geri Geliyor');
  });

  it('asks the tied list for the parcels with a door gap when the address says so', async () => {
    const { lastAsk } = await render({ url: '/order-tracking/parcels?tab=tied&gap=1' });

    expect(lastAsk()).toMatchObject({ Waiting: false, HasDoorGap: true });
  });

  // The quick filter over the Bağlı list — the Siparişler lines' way: the number is the whole tenant's (the counts' own
  // read, whatever the filters show), pressed it shows only those parcels and stays, filled with a ✕, until pressed again.
  // "Yok say": a waiting parcel a person does not want in the list is set aside — kept, in a tab of its own, and taken back
  // from there. One row asks nothing (it is taken back as easily); the bulk names its count and asks first.
  describe('setting parcels aside', () => {
    it('counts the parcels set aside in a tab of their own', async () => {
      const { host } = await render({
        counts: { waiting: 571, tied: 452, uploads: 4, doorGaps: 0, dismissed: 37 },
      });

      expect(host.textContent).toContain('Set aside 37');
    });

    it('sets a waiting parcel aside from its row, asking nothing, and tells how many', async () => {
      const { button, dismissDhlParcels, ask, toast } = await render({ items: [parcel()] });

      button('orderTracking.dhl.dismiss')!.click();

      await vi.waitFor(() => expect(toast.success).toHaveBeenCalledTimes(1));
      expect(dismissDhlParcels).toHaveBeenCalledWith({ parcelIds: [9] });
      expect(ask).not.toHaveBeenCalled();
    });

    // What a person confirmed is what happens: the count on the button goes with the request, and the question is the
    // list's own — never the rows picked.
    it('asks first, naming the count, then sets aside what the list shows', async () => {
      const { button, dismissDhlParcels, ask, toast } = await render({
        url: '/order-tracking/parcels?q=mert&step=Delivered',
        items: [parcel({ id: 1 }), parcel({ id: 2, trackingNumber: '100000007045' })],
      });

      expect(button('orderTracking.dhl.dismissAll')).toBeDefined();
      button('orderTracking.dhl.dismissAll')!.click();

      await vi.waitFor(() => expect(dismissDhlParcels).toHaveBeenCalledTimes(1));
      expect(ask).toHaveBeenCalledTimes(1);
      const body = dismissDhlParcels.mock.calls[0]![0];
      expect(body).toMatchObject({ searchTerm: 'mert', steps: ['Delivered'], expectedCount: 2 });
      expect(body.parcelIds).toBeUndefined();
      await vi.waitFor(() => expect(toast.success).toHaveBeenCalledTimes(1));
    });

    it('sets nothing aside when the question is answered no', async () => {
      const { button, dismissDhlParcels, ask } = await render({ confirms: false });

      button('orderTracking.dhl.dismissAll')!.click();

      await vi.waitFor(() => expect(ask).toHaveBeenCalledTimes(1));
      expect(dismissDhlParcels).not.toHaveBeenCalled();
    });

    it('offers no bulk when the list shows nothing', async () => {
      const { button } = await render({ items: [] });

      expect(button('orderTracking.dhl.dismissAll')).toBeUndefined();
    });

    // A tied parcel is untied before it is set aside, so the tied tab offers no "Yok say" and no bulk.
    it('offers "Yok say" on the waiting tab alone', async () => {
      const tied = { waitReason: null, best: null } as const;
      const { button } = await render({
        url: '/order-tracking/parcels?tab=tied',
        items: [parcel({ ...tied })],
      });

      expect(button('orderTracking.dhl.dismiss')).toBeUndefined();
      expect(button('orderTracking.dhl.dismissAll')).toBeUndefined();
    });

    it('draws the set-aside tab with "Geri al" on each row, and takes a parcel back without asking', async () => {
      const aside = { waitReason: 'Dismissed', best: null } as const;
      const { button, lastAsk, restoreDhlParcels, ask } = await render({
        url: '/order-tracking/parcels?tab=dismissed',
        items: [parcel({ ...aside })],
      });

      expect(lastAsk()).toMatchObject({ Dismissed: true });
      expect(button('orderTracking.dhl.dismiss')).toBeUndefined();
      button('orderTracking.dhl.restore')!.click();

      await vi.waitFor(() => expect(restoreDhlParcels).toHaveBeenCalledWith({ parcelIds: [9] }));
      expect(ask).not.toHaveBeenCalled();
    });

    it('takes back everything the set-aside list shows, asking first with the count', async () => {
      const aside = { waitReason: 'Dismissed', best: null } as const;
      const { button, ask, restoreDhlParcels } = await render({
        url: '/order-tracking/parcels?tab=dismissed&q=mert',
        items: [parcel({ ...aside, id: 1 }), parcel({ ...aside, id: 2, trackingNumber: '100000007045' })],
      });

      button('orderTracking.dhl.restoreAll')!.click();

      await vi.waitFor(() => expect(restoreDhlParcels).toHaveBeenCalledTimes(1));
      expect(ask).toHaveBeenCalledTimes(1);
      expect(restoreDhlParcels.mock.calls[0]![0]).toMatchObject({ searchTerm: 'mert', expectedCount: 2 });
    });

    // The upload's answer says how many parcels a person had set aside, apart from those that wait.
    it('says in the upload’s summary how many parcels were set aside', async () => {
      const { pick, toast } = await render({
        importDhlExport: vi.fn(() => of(upload({ dismissed: 3 }))),
      });

      pick(new File(['x'], 'rapor.xls'));

      await vi.waitFor(() => expect(toast.success).toHaveBeenCalled());
      expect(String(toast.success.mock.calls.at(-1)![0])).toContain('orderTracking.dhl.summary.dismissed');
    });
  });

  describe('the door-gap line', () => {
    const line = (host: HTMLElement) =>
      host.querySelector<HTMLButtonElement>('[data-testid="door-gaps-line"]');
    const withGaps = { waiting: 571, tied: 452, uploads: 4, doorGaps: 3 } as DhlCountsDto;

    it('says how many tied parcels have a door gap; pressed it shows them alone, pressed again lets them go', async () => {
      const { host, settle, lastAsk, router } = await render({
        url: '/order-tracking/parcels?tab=tied',
        counts: withGaps,
      });

      expect(line(host)?.textContent).toContain('orderTracking.dhl.gap.count');
      expect(line(host)?.querySelector('.pi-times')).toBeNull();

      line(host)!.click();
      await vi.waitFor(async () => {
        await settle();
        expect(lastAsk()).toMatchObject({ Waiting: false, HasDoorGap: true });
        expect(router.url).toBe('/order-tracking/parcels?tab=tied&gap=1');
      });
      expect(line(host)?.querySelector('.pi-times')).not.toBeNull();

      line(host)!.click();
      await vi.waitFor(async () => {
        await settle();
        expect(lastAsk()?.HasDoorGap).toBeUndefined();
      });
      expect(line(host)?.querySelector('.pi-times')).toBeNull();
    });

    // A waiting parcel holds no order, so it has no gap: the line belongs to the Bağlı tab alone.
    it('is drawn on the tied tab only, and only while there is a gap to count', async () => {
      const waiting = await render({ counts: withGaps });
      expect(line(waiting.host)).toBeNull();

      TestBed.resetTestingModule();
      const none = await render({
        url: '/order-tracking/parcels?tab=tied',
        counts: { ...withGaps, doorGaps: 0 },
      });
      expect(line(none.host)).toBeNull();
    });
  });

  // After a tie the red amount tag of the waiting list is gone; the gap stays on the tied parcel until the order is put
  // right — and only on the parcels that have one.
  it('says on a tied parcel that its orders expect another amount than DHL collected', async () => {
    const tied = { waitReason: null, best: null } as const;
    const { host } = await render({
      url: '/order-tracking/parcels?tab=tied',
      items: [
        parcel({
          ...tied,
          id: 1,
          orders: [{ id: 77, number: 13, expectedDoorAmount: 1259 }],
          doorGap: { dhl: 0, orders: 1259 },
        }),
        parcel({
          ...tied,
          id: 2,
          trackingNumber: '100000007045',
          orders: [{ id: 78, number: 14, expectedDoorAmount: 2000 }],
        }),
      ],
    });

    const gaps = host.querySelectorAll('app-dhl-door-gap');
    expect(gaps).toHaveLength(1);
    expect(gaps[0]!.closest('tr')?.textContent).toContain('#13');
  });

  // One tap ties a parcel only where the name agrees; otherwise the person picks in the sheet.
  it('offers Eşleştir when the best offer’s name agrees, and ties it as offered', async () => {
    const { button, tieDhlParcel } = await render({ items: [parcel({ best: best('Partial') })] });

    button('orderTracking.dhl.tie')!.click();

    expect(tieDhlParcel).toHaveBeenCalledWith(9, { orderIds: [77], takeDhlAmount: false });
    expect(button('orderTracking.dhl.other')).toBeDefined();
  });

  // One customer's Monday and Tuesday orders of one amount: the parcel fits both alike, so no one tap picks for the
  // person; the offer says another is as good, and the sheet is the way.
  it('offers no Eşleştir while another offer is just as good, and says so', async () => {
    const { button, host } = await render({
      items: [parcel({ best: { ...best('Same'), rivals: 1 } })],
    });

    expect(button('orderTracking.dhl.tie')).toBeUndefined();
    expect(button('orderTracking.dhl.other')).toBeDefined();
    expect(host.textContent).toContain('orderTracking.dhl.rivals');
  });

  it.each(['Different', 'Near'] as const)(
    'offers no Eşleştir when the name is %s, only Başka sipariş',
    async (name) => {
      const { button } = await render({ items: [parcel({ best: best(name) })] });

      expect(button('orderTracking.dhl.tie')).toBeUndefined();
      expect(button('orderTracking.dhl.other')).toBeDefined();
    },
  );

  it('says an offer’s order was shipped by hand', async () => {
    const { host } = await render();

    expect(host.textContent).toContain('orderTracking.dhl.shippedByHand');
  });

  // One column for the offer, two lines high like the recipient's cell beside it: who the order is for (name, province),
  // then what it costs and whether it was shipped by hand.
  it('draws the best offer in one desk cell of two lines', async () => {
    const { host } = await render({ items: [parcel()] });

    const cells = [...host.querySelectorAll('tbody tr:first-child td')];
    const text = (cell: Element | undefined) => cell?.textContent?.replace(/\s+/g, ' ').trim();
    const offer = cells.find((cell) => text(cell)?.includes('#1372'))!;
    const [who, cost] = [...offer.querySelectorAll('app-dhl-agreement > span')];

    expect(host.querySelectorAll('thead th')).toHaveLength(cells.length);
    expect(who!.textContent).toContain('Hande Karaca');
    expect(who!.textContent).toContain('Gaziantep');
    expect(who!.querySelectorAll('p-tag')).toHaveLength(2);
    expect(text(cost)).toContain('2,000');
    expect(text(cost)).toContain('orderTracking.dhl.shippedByHand');
  });

  // The desk table is striped and ruled (owner, 2026-11-04): a row is two lines high and read across, many rows deep.
  it('draws the desk table striped, with its gridlines', async () => {
    const { host } = await render({ items: [parcel()] });

    const table = host.querySelector('p-table')!;

    expect(table.className).toContain('p-datatable-striped');
    expect(table.className).toContain('p-datatable-gridlines');
  });

  // The buttons are one under the other in two rows of equal height: Eşleştir in the first; Başka sipariş and "Yok say"
  // (an icon on the desk) side by side in the second — in every row, so a button is never where the one above it is not
  // and a third line never makes the row taller.
  it.each([
    ['Same', true],
    ['Different', false],
  ] as const)(
    'puts Eşleştir in the first row, Başka sipariş and Yok say in the second, the name %s',
    async (name, ties) => {
      const { host } = await render({ items: [parcel({ best: best(name) })] });

      const actions = host.querySelector('tbody tr:first-child td:last-child > div')!;
      const second = actions.querySelector('.row-start-2')!;
      const [other, dismiss] = [...second.querySelectorAll('button')];

      expect(actions.className).toContain('grid-rows-2');
      expect(actions.querySelectorAll('button')).toHaveLength(ties ? 3 : 2);
      expect(second.querySelectorAll('button')).toHaveLength(2);
      expect(other!.textContent).toContain('orderTracking.dhl.other');
      expect(dismiss!.getAttribute('title')).toBe('orderTracking.dhl.dismiss');
      if (ties) {
        const [tie] = [...actions.querySelectorAll('button')];
        expect(tie!.className).toContain('row-start-1');
        expect(second.contains(tie!)).toBe(false);
      }
    },
  );

  it('uploads a file, reads the counts and the list again, and lists the rows it could not read', async () => {
    const reply = new Subject<DhlUploadDto>();
    const { pick, settle, button, getDhlCounts, getDhlParcels, toast, host } = await render({
      importDhlExport: vi.fn(() => reply),
    });
    const counted = getDhlCounts.mock.calls.length;
    const listed = getDhlParcels.mock.calls.length;

    pick(new File(['x'], 'rapor.xls'));
    await settle();
    // A second tap while the file is on its way would send it twice.
    expect(button('orderTracking.dhl.upload')!.disabled).toBe(true);

    reply.next(
      upload({
        unreadable: 1,
        unreadRows: [{ rowNumber: 14, trackingNumber: '100000000099', reason: 'NoRecipient' }],
      }),
    );
    reply.complete();

    await vi.waitFor(async () => {
      await settle();
      expect(toast.success).toHaveBeenCalled();
      expect(getDhlCounts.mock.calls.length).toBeGreaterThan(counted);
      expect(getDhlParcels.mock.calls.length).toBeGreaterThan(listed);
      expect(document.body.textContent).toContain('100000000099');
      expect(button('orderTracking.dhl.upload')!.disabled).toBe(false);
    });
    expect(host).toBeTruthy();
  });
});
