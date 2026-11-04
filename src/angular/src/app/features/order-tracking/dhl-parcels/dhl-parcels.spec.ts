import { Component, input, model, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import type {
  DhlCountsDto,
  DhlParcelListItemDto,
  DhlSuggestionDto,
  DhlUploadDto,
  GetDhlParcelsParams,
  PaginatedListOfDhlParcelListItemDto,
  PaginatedListOfDhlUploadDto,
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
  uploadedAt: '2026-11-03T15:21:00Z',
  uploadedBy: 'Ünal',
  fileName: 'rapor.xls',
  rows: 1800,
  tied: 0,
  updated: 452,
  waiting: 571,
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
  'orderTracking.dhl.tab.waiting': 'Waiting',
  'orderTracking.dhl.tab.tied': 'Tied',
  'orderTracking.dhl.tab.uploads': 'Uploads',
  'orderTracking.dhl.chip.lastAt': 'Last: {{at}}',
  'orderTracking.dhl.chip.range': '{{range}}',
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
} = {}) {
  const getDhlParcels = vi.fn<
    (params: GetDhlParcelsParams) => Observable<PaginatedListOfDhlParcelListItemDto>
  >(() => of(page(items)));
  const getDhlCounts = vi.fn(() => of(counts));
  const getLastDhlUpload = vi.fn(() => of(last));
  const getDhlUploads = vi.fn(() => of(page([]) as PaginatedListOfDhlUploadDto));
  const tieDhlParcel = vi.fn(() => of(undefined));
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
        },
      },
      { provide: OrderTrackingLookups, useValue: { setup: signal(undefined), places: signal([]) } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
      { provide: ToastHelper, useValue: toast },
      { provide: ConfirmDialogHelper, useValue: { confirmRemove: vi.fn() } },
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
  const button = (words: string) =>
    [...host.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent?.includes(words),
    );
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
  };
}

describe('DhlParcels', () => {
  // The tabs say where the tenant's parcels stand — every upload's, whatever the filter shows — and the tags over
  // them say what the last upload did; nothing is said twice.
  it('counts the waiting and the tied parcels in the tabs, and tells of the last upload', async () => {
    const { host } = await render();

    expect(host.textContent).toContain('Waiting 571');
    expect(host.textContent).toContain('Tied 452');
    expect(host.querySelector('[data-testid="dhl-chips"] button')).toBeNull();
    expect(host.textContent).toContain('Last: 3 Nov');
    expect(host.textContent).toContain('· Ünal');
    expect(host.textContent).toContain('1 Oct – 2 Nov');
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

  // The buttons are one under the other in two rows of equal height: Eşleştir in the first, Başka sipariş in the second,
  // in every row — so a button is never where the one above it is not.
  it.each([
    ['Same', true],
    ['Different', false],
  ] as const)(
    'puts Eşleştir in the first row and Başka sipariş in the second, the name %s',
    async (name, ties) => {
      const { host } = await render({ items: [parcel({ best: best(name) })] });

      const actions = host.querySelector('tbody tr:first-child td:last-child > div')!;
      const buttons = [...actions.querySelectorAll('button')];
      const other = buttons.at(-1)!;

      expect(actions.className).toContain('grid-rows-2');
      expect(buttons).toHaveLength(ties ? 2 : 1);
      expect(other.textContent).toContain('orderTracking.dhl.other');
      expect(other.className).toContain('row-start-2');
      if (ties) expect(buttons[0]!.className).toContain('row-start-1');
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
