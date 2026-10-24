import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import type { OrderTrackingStatusDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { of } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { SyncTab } from './sync-tab';

const status: OrderTrackingStatusDto = {
  isConnected: true,
  importFrom: '2026-09-21',
  ordersCheckedUntil: '2026-10-21T09:00:00Z',
  catalogSyncedAt: '2026-10-21T08:00:00Z',
  connectionRefusedAt: null,
};

/** The import date's picker, as its template binds it. */
interface SyncSeams {
  importFrom: WritableSignal<Date | null>;
}

async function render() {
  TestBed.configureTestingModule({
    imports: [SyncTab],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: {} },
      { provide: IkasConnectionService, useValue: { getIkasConnection: () => of(null) } },
      { provide: ToastHelper, useValue: {} },
    ],
  }).overrideComponent(SyncTab, { set: { template: '', imports: [] } });

  const fixture = TestBed.createComponent(SyncTab);
  fixture.componentRef.setInput('status', status);
  fixture.detectChanges();
  return { fixture, tab: fixture.componentInstance as unknown as SyncSeams };
}

describe('SyncTab', () => {
  // "Şimdi eşitle", or a save on another tab, reads the setup again: the same stored day in a new object. A
  // day picked and not saved yet must stay in the picker.
  it('keeps a picked import day when the setup is read again with the same stored day', async () => {
    const { fixture, tab } = await render();
    const picked = new Date(2026, 8, 1);

    tab.importFrom.set(picked);
    fixture.componentRef.setInput('status', {
      ...status,
      ordersCheckedUntil: '2026-10-21T09:02:00Z',
    });
    fixture.detectChanges();

    expect(tab.importFrom()).toBe(picked);
  });

  it('starts over from the stored day once a new one is stored', async () => {
    const { fixture, tab } = await render();

    tab.importFrom.set(new Date(2026, 8, 1));
    fixture.componentRef.setInput('status', { ...status, importFrom: '2026-09-01' });
    fixture.detectChanges();

    expect(tab.importFrom()?.getDate()).toBe(1);
    expect(tab.importFrom()?.getMonth()).toBe(8);
  });
});
