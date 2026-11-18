import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import type { DhlExportSetupDto, OrderTrackingStatusDto, UserProfileDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { of, Subject, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { SyncTab } from './sync-tab';

const status: OrderTrackingStatusDto = {
  isConnected: true,
  importFrom: '2026-09-21',
  ordersCheckedUntil: '2026-10-21T09:00:00Z',
  catalogSyncedAt: '2026-10-21T08:00:00Z',
  connectionRefusedAt: null,
};

const dhl: DhlExportSetupDto = { on: false, lastRefusedShipDay: '', matchWindowDays: 3 };

/** The import date's picker and the DHL switch, as its template binds them. */
interface SyncSeams {
  importFrom: WritableSignal<Date | null>;
  dhlOn: WritableSignal<boolean>;
  saving(): boolean;
  setDhl(on: boolean): Promise<void>;
}

async function render(api: Partial<Record<keyof OrderTrackingService, unknown>> = {}) {
  const changed = vi.fn();
  TestBed.configureTestingModule({
    imports: [SyncTab],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: api },
      { provide: IkasConnectionService, useValue: { getIkasConnection: () => of(null) } },
      { provide: ToastHelper, useValue: {} },
    ],
  }).overrideComponent(SyncTab, { set: { template: '', imports: [] } });

  const fixture = TestBed.createComponent(SyncTab);
  fixture.componentRef.setInput('status', status);
  fixture.componentRef.setInput('dhl', dhl);
  fixture.componentInstance.changed.subscribe(changed);
  fixture.detectChanges();
  return { fixture, changed, tab: fixture.componentInstance as unknown as SyncSeams };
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

  it('turning DHL on calls setDhlExport({ on: true })', async () => {
    const setDhlExport = vi.fn(() => of(undefined));
    const { tab, changed } = await render({ setDhlExport });

    await tab.setDhl(true);

    expect(setDhlExport).toHaveBeenCalledWith({ on: true });
    expect(tab.dhlOn()).toBe(true);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  // The side menu's Kargolar row follows the session's flag, so a saved switch moves it with no reload.
  it('tells the session the switch was saved, so the menu follows', async () => {
    const setDhlExport = vi.fn(() => of(undefined));
    const { tab } = await render({ setDhlExport });
    const session = TestBed.inject(SessionStore);
    session.setUser({
      id: 1,
      email: 'a@b.c',
      roles: [],
      dhlExportOn: false,
    } as unknown as UserProfileDto);

    await tab.setDhl(true);
    expect(session.dhlExportOn()).toBe(true);

    await tab.setDhl(false);
    expect(session.dhlExportOn()).toBe(false);
  });

  it('leaves the session as it was when the server refuses', async () => {
    const setDhlExport = vi.fn(() => throwError(() => new Error('refused')));
    const { tab } = await render({ setDhlExport });
    const session = TestBed.inject(SessionStore);
    session.setUser({
      id: 1,
      email: 'a@b.c',
      roles: [],
      dhlExportOn: false,
    } as unknown as UserProfileDto);

    await tab.setDhl(true);

    expect(session.dhlExportOn()).toBe(false);
  });

  // Two quick turns would race: the second would be sent while the first is still on its way, and either could land last.
  it('holds the switch while its save is on its way', async () => {
    const reply = new Subject<undefined>();
    const setDhlExport = vi.fn(() => reply);
    const { tab, changed } = await render({ setDhlExport });

    const sent = tab.setDhl(true);
    expect(tab.saving()).toBe(true);

    reply.next(undefined);
    reply.complete();
    await sent;

    expect(tab.saving()).toBe(false);
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it('puts the switch back when the server refuses', async () => {
    const setDhlExport = vi.fn(() => throwError(() => new Error('refused')));
    const { tab, changed } = await render({ setDhlExport });

    await tab.setDhl(true);

    expect(tab.dhlOn()).toBe(false);
    expect(changed).not.toHaveBeenCalled();
  });

  it('follows the setup when it is read again with another answer', async () => {
    const { fixture, tab } = await render({});

    fixture.componentRef.setInput('dhl', { ...dhl, on: true });
    fixture.detectChanges();

    expect(tab.dhlOn()).toBe(true);
  });
});
