import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type {
  DhlUploadDto,
  GetDhlUploadsParams,
  PaginatedListOfDhlUploadDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore } from '@core/state';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { DhlUploadJournal } from './dhl-upload-journal';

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
  uploadedAt: '2026-11-03T15:40:00Z',
  uploadedBy: 'Ünal',
  fileName: 'GonderiTakip_164917.xls',
  rows: 264,
  tied: 3,
  updated: 100,
  waiting: 161,
  dismissed: 0,
  skipped: 0,
  unreadable: 0,
  unreadRows: [],
  lastRefusedShipDay: '2026-10-15',
  rangeFrom: '2026-10-26',
  rangeTo: '2026-11-02',
  ...over,
});

async function render(mobile: boolean, uploads: DhlUploadDto[]) {
  const getDhlUploads = vi.fn<
    (params: GetDhlUploadsParams) => Observable<PaginatedListOfDhlUploadDto>
  >(() =>
    of({
      items: uploads,
      pageNumber: 1,
      pageSize: 25,
      totalPages: 1,
      totalCount: uploads.length,
      hasPreviousPage: false,
      hasNextPage: false,
    }),
  );
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting({}),
      { provide: OrderTrackingService, useValue: { getDhlUploads } },
      { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlUploadJournal);
  const host = fixture.nativeElement as HTMLElement;
  await vi.waitFor(async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(getDhlUploads).toHaveBeenCalled();
    expect(host.textContent).toContain('Ünal');
  });
  return { host, fixture, getDhlUploads };
}

describe('DhlUploadJournal', () => {
  it('lists each upload with the days its report covered and what became of its rows', async () => {
    const { host } = await render(false, [
      upload(),
      upload({ id: 2, rangeFrom: null, rangeTo: null, skipped: 777, unreadable: 2 }),
    ]);

    const rows = [...host.querySelectorAll('tbody tr')].map((r) => r.textContent ?? '');
    expect(rows).toHaveLength(2);
    expect(rows[0]).toContain('26 Oct – 2 Nov');
    expect(rows[0]).toContain('GonderiTakip_164917.xls');
    expect(rows[0]).toContain('264');
    expect(rows[0]).toContain('161');
    // An upload made before the journal kept the report's days says none.
    expect(rows[1]).toContain('—');
    expect(rows[1]).toContain('777');
  });

  // The parcels a person had set aside are a count of their own, beside those that wait — on a desk and on a phone.
  it('counts the parcels set aside apart from those that wait', async () => {
    const desk = await render(false, [upload({ waiting: 161, dismissed: 37 })]);
    expect(desk.host.querySelector('tbody tr')?.textContent).toContain('37');
    expect(desk.host.querySelector('thead')?.textContent).toContain('orderTracking.dhl.journal.dismissed');

    TestBed.resetTestingModule();
    const phone = await render(true, [upload({ dismissed: 37 })]);
    expect(phone.host.querySelector('li')?.textContent).toContain(
      'orderTracking.dhl.journal.dismissed 37',
    );
  });

  it('asks a page of the journal, newest first being the server’s', async () => {
    const { getDhlUploads } = await render(false, [upload()]);

    expect(getDhlUploads.mock.calls[0][0]).toMatchObject({ PageNumber: 1 });
  });

  it('lists the uploads as rows of their own on a phone', async () => {
    const { host } = await render(true, [upload()]);

    expect(host.querySelector('p-table')).toBeNull();
    expect(host.querySelector('li')?.textContent).toContain('26 Oct – 2 Nov');
  });
});
