import { Component, input, model, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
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
import { NavigationStore } from '@core/state';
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

async function render({
  last = null as DhlUploadDto | null,
  importDhlExport = vi.fn<(body: { file: Blob }) => Observable<DhlUploadDto>>(() =>
    of(upload({ rows: 30, tied: 20, waiting: 10 })),
  ),
} = {}) {
  const getDhlParcels = vi.fn<
    (params: GetDhlParcelsParams) => Observable<PaginatedListOfDhlParcelListItemDto>
  >(() => of(page([parcel])));
  const getLastDhlUpload = vi.fn(() => of(last));
  TestBed.overrideComponent(DhlParcels, {
    remove: { imports: [DhlMatchSheet, DhlGuide] },
    add: { imports: [SheetStub, GuideStub] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(translations),
      {
        provide: OrderTrackingService,
        useValue: { getDhlParcels, getLastDhlUpload, importDhlExport },
      },
      { provide: NavigationStore, useValue: { isMobile: signal(true) } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlParcels);
  const host = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await vi.waitFor(async () => {
    await settle();
    expect(host.textContent).toContain('ASLI YILMAZ');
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
  return { fixture, host, settle, pick, uploadButton, getDhlParcels, getLastDhlUpload };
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
});
