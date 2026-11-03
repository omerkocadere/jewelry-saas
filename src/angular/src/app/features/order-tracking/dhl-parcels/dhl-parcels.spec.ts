import { Component, input, model, output } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import type {
  DhlParcelListItemDto,
  DhlUploadDto,
  GetDhlParcelsParams,
  PaginatedListOfDhlParcelListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, Subject, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { DhlGuide } from './dhl-guide';
import { DhlMatchSheet } from './dhl-match-sheet';
import { DhlParcels } from './dhl-parcels';

// The sheet and the guide are their own business: here they stand in by selector.
@Component({ selector: 'app-dhl-match-sheet', template: '' })
class SheetStub {
  readonly visible = model(false);
  readonly parcel = input<unknown>();
  readonly tied = output();
}

@Component({ selector: 'app-dhl-guide', template: '' })
class GuideStub {}

const upload = (over: Partial<DhlUploadDto> = {}): DhlUploadDto => ({
  id: 1,
  uploadedAt: '2026-11-02T14:28:00Z',
  uploadedBy: 'Ayşe',
  fileName: 'rapor.xls',
  rows: 12,
  tied: 7,
  updated: 0,
  waiting: 5,
  skipped: 0,
  unreadable: 0,
  unreadRows: [],
  lastRefusedShipDay: '2026-10-15',
  ...over,
});

const parcel: DhlParcelListItemDto = {
  id: 9,
  trackingNumber: '123456785212',
  shippedOn: '2026-10-24',
  recipientName: 'ASLI YILMAZ',
  city: 'İZMİR',
  doorAmount: 3000,
  step: 'Delivered',
  statusText: 'Teslim Edildi',
  orderIds: [],
  waitReason: 'NoOrder',
  waitOrderNumber: null,
  best: null,
};

const page = (items: DhlParcelListItemDto[]): PaginatedListOfDhlParcelListItemDto => ({
  items,
  pageNumber: 1,
  pageSize: 20,
  totalPages: 1,
  totalCount: items.length,
  hasPreviousPage: false,
  hasNextPage: false,
});

const translations = {
  'orderTracking.dhl.summary.rows': '{{count}} rows',
  'orderTracking.dhl.summary.tied': '{{count}} tied',
  'orderTracking.dhl.summary.waiting': '{{count}} waiting',
  'orderTracking.dhl.summary.skipped': '{{count}} rows shipped on or before {{day}} — not read.',
};

@Component({ template: '' })
class OrdersPage {}

/** What the specs reach past the template for: the list's state, to retry it as the load error's button does. */
interface PageSeams {
  parcels: { retry(): void };
}

async function render({
  last = null as DhlUploadDto | null,
  items = [parcel],
  url = '/order-tracking/parcels',
  importDhlExport = vi.fn<(body: { file: Blob }) => Observable<DhlUploadDto>>(() =>
    of(upload({ rows: 30, tied: 20, waiting: 10 })),
  ),
} = {}) {
  const getDhlParcels = vi.fn<
    (params: GetDhlParcelsParams) => Observable<PaginatedListOfDhlParcelListItemDto>
  >((params) =>
    // The tab's count asks one parcel; the list asks its page.
    of(page(params.PageSize === 1 ? [parcel] : items)),
  );
  const getLastDhlUpload = vi.fn(() => of(last));
  TestBed.overrideComponent(DhlParcels, {
    remove: { imports: [DhlMatchSheet, DhlGuide] },
    add: { imports: [SheetStub, GuideStub] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([
        { path: 'order-tracking', component: OrdersPage },
        { path: 'order-tracking/parcels', component: OrdersPage },
      ]),
      provideTranslocoTesting(translations),
      {
        provide: OrderTrackingService,
        useValue: { getDhlParcels, getLastDhlUpload, importDhlExport },
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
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
    expect(getLastDhlUpload).toHaveBeenCalled();
    expect(getDhlParcels.mock.calls.some(([params]) => params.PageSize !== 1)).toBe(true);
    if (items.length) expect(host.textContent).toContain('ASLI YILMAZ');
    else expect(host.querySelector('app-empty-state')).not.toBeNull();
  });

  /** Picks a file in the hidden input, as the browser does after "DHL Excel yükle". */
  const pick = (file: File) => {
    const input = host.querySelector<HTMLInputElement>('input[type="file"]')!;
    Object.defineProperty(input, 'files', { value: [file], configurable: true });
    input.dispatchEvent(new Event('change'));
  };
  const uploadButton = () =>
    [...host.querySelectorAll<HTMLButtonElement>('button')].find((b) =>
      b.textContent?.includes('orderTracking.dhl.upload'),
    )!;
  /** The list's own reads — not the tab's count. */
  const listReads = () =>
    getDhlParcels.mock.calls.map(([params]) => params).filter((params) => params.PageSize !== 1);
  const countReads = () =>
    getDhlParcels.mock.calls.filter(([params]) => params.PageSize === 1).length;
  /** A tab of the selectbutton, by its label: PrimeNG draws each as a toggle button of its own. */
  const tabButton = (label: string) =>
    [...host.querySelectorAll<HTMLElement>('p-selectbutton p-togglebutton')].find((b) =>
      b.textContent?.includes(label),
    )!;
  return {
    fixture,
    host,
    settle,
    pick,
    uploadButton,
    getDhlParcels,
    getLastDhlUpload,
    listReads,
    countReads,
    tabButton,
    router,
    page: fixture.componentInstance as unknown as PageSeams,
  };
}

describe('DhlParcels', () => {
  it('uploading a file posts it and reloads the list and the summary', async () => {
    const importDhlExport = vi.fn(() => of(upload({ rows: 30, tied: 20, waiting: 10 })));
    const { host, settle, pick, getDhlParcels } = await render({ importDhlExport });
    const listReads = getDhlParcels.mock.calls.length;
    const file = new File(['x'], 'rapor.xls');

    pick(file);

    await vi.waitFor(async () => {
      await settle();
      expect(importDhlExport).toHaveBeenCalledWith({ file });
      // The answer is the new summary: shown at once, never asked for again.
      expect(host.textContent).toContain('30 rows');
      expect(host.textContent).toContain('20 tied');
      expect(host.textContent).toContain('10 waiting');
      // The list, and the waiting count on its tab, are read again.
      expect(getDhlParcels.mock.calls.length).toBeGreaterThan(listReads);
    });
  });

  // A second tap while the first file is on its way would send it twice.
  it('holds the upload button while a file is on its way', async () => {
    const reply = new Subject<DhlUploadDto>();
    const { settle, pick, uploadButton } = await render({ importDhlExport: vi.fn(() => reply) });

    pick(new File(['x'], 'rapor.xls'));
    await settle();
    expect(uploadButton().disabled).toBe(true);

    reply.next(upload());
    reply.complete();
    await vi.waitFor(async () => {
      await settle();
      expect(uploadButton().disabled).toBe(false);
    });
  });

  it('shows the cutoff note when rows were skipped', async () => {
    const { host } = await render({ last: upload({ skipped: 240 }) });

    expect(host.textContent).toContain('240 rows shipped on or before 15 Oct — not read.');
  });

  it('says nothing of the cutoff when no row was skipped', async () => {
    const { host } = await render({ last: upload({ skipped: 0 }) });

    expect(host.textContent).toContain('12 rows');
    expect(host.textContent).not.toContain('not read');
  });

  // Before the first upload, "no parcel waits: every parcel is tied" would be a lie: nothing has been read yet.
  it('points at the upload, not at tied parcels, before the first upload', async () => {
    const { host } = await render({ last: null, items: [] });

    expect(host.textContent).toContain('orderTracking.dhl.emptyNoUpload');
    expect(host.textContent).not.toContain('orderTracking.dhl.emptyWaiting');
  });

  it('says no parcel waits once an upload has been read', async () => {
    const { host } = await render({ last: upload(), items: [] });

    expect(host.textContent).toContain('orderTracking.dhl.emptyWaiting');
    expect(host.textContent).not.toContain('orderTracking.dhl.emptyNoUpload');
  });

  // The list's retry — its load error's button, or the panel's refresh — reads the tab's number too.
  it('reads the waiting count again when the list is retried', async () => {
    const { page, settle, countReads } = await render();
    const before = countReads();

    page.parcels.retry();

    await vi.waitFor(async () => {
      await settle();
      expect(countReads()).toBeGreaterThan(before);
    });
  });

  // Back from a tied parcel's order lands on the address the list left: the tied list, not the waiting one.
  it('opens on the tab the address names', async () => {
    const { listReads } = await render({ url: '/order-tracking/parcels?tab=tied' });

    expect(listReads().every((params) => params.Waiting === false)).toBe(true);
  });

  it('writes the tied tab into the address, and leaves the waiting one out', async () => {
    const { settle, tabButton, router, listReads } = await render();
    expect(router.url).toBe('/order-tracking/parcels');

    tabButton('orderTracking.dhl.tab.tied').click();
    await vi.waitFor(async () => {
      await settle();
      expect(router.url).toBe('/order-tracking/parcels?tab=tied');
      expect(listReads().at(-1)?.Waiting).toBe(false);
    });

    tabButton('orderTracking.dhl.tab.waiting').click();
    await vi.waitFor(async () => {
      await settle();
      expect(router.url).toBe('/order-tracking/parcels');
    });
  });
});
