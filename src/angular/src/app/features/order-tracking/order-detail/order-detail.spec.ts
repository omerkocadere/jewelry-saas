import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderDetail } from './order-detail';

/** The drawer's own methods and signals, which its template reaches and a spec has to as well. */
interface Internals {
  cancel(web: boolean): void;
  dismissDuplicate(dismissed: boolean): Promise<void>;
  duplicateAnswer(): { dismissed: boolean; label: string; icon: string } | null;
  stillToCancelOnIkas(): boolean;
}

type Confirm = (operation: () => Observable<unknown>, options: { message: string }) => void;

const detail = (over: Partial<TrackedOrderDetailDto> = {}): TrackedOrderDetailDto =>
  ({
    order: { id: 7, number: 1006, status: 'Open', duplicates: [], markedUpdatedAt: null },
    isManual: false,
    channelStatus: null,
    duplicateDismissedAt: null,
    ...over,
  }) as unknown as TrackedOrderDetailDto;

const cancelled = (channelStatus: TrackedOrderDetailDto['channelStatus'], isManual = false) =>
  detail({
    isManual,
    channelStatus,
    order: { ...detail().order, status: 'Cancelled' },
  });

async function render(held = detail()) {
  const confirm = vi.fn<Confirm>();
  const dismiss = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  // What the drawer draws is its children's specs' business: here it is its logic alone.
  TestBed.overrideComponent(OrderDetail, { set: { imports: [], template: '' } });
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrder: () => of(held),
          cancelTrackedOrder: () => of(undefined),
          dismissTrackedOrderDuplicate: dismiss,
        },
      },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: confirm } },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: NavigationStore, useValue: { isMobile: signal(false) } },
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(OrderDetail);
  const changed = vi.fn();
  fixture.componentInstance.changed.subscribe(changed);
  fixture.componentRef.setInput('orderId', 7);
  await fixture.whenStable();
  return {
    drawer: fixture.componentInstance as unknown as Internals,
    confirm,
    dismiss,
    changed,
  };
}

describe('OrderDetail', () => {
  // A web order cancelled in the panel is still open on the web shop: the confirmation says so before.
  it('says in the cancel confirmation of a web order that it is to be cancelled in ikas too', async () => {
    const { drawer, confirm } = await render();

    drawer.cancel(true);
    drawer.cancel(false);

    const [web, typed] = confirm.mock.calls.map(([, options]) => options.message);
    expect(web).toContain('orderTracking.detail.cancelMessage');
    expect(web).toContain('orderTracking.web.cancelOnIkas');
    expect(typed).toBe('orderTracking.detail.cancelMessage');
  });

  // Until ikas reports the cancel — null is "not reported" — the drawer keeps saying it; a typed order has no ikas.
  it('says a web order cancelled here is to be cancelled in ikas, until ikas reports it', async () => {
    expect((await render(cancelled(null))).drawer.stillToCancelOnIkas()).toBe(true);
    TestBed.resetTestingModule();
    expect((await render(cancelled('Open'))).drawer.stillToCancelOnIkas()).toBe(true);
    TestBed.resetTestingModule();
    expect((await render(cancelled('Cancelled'))).drawer.stillToCancelOnIkas()).toBe(false);
    TestBed.resetTestingModule();
    expect((await render(cancelled(null, true))).drawer.stillToCancelOnIkas()).toBe(false);
    TestBed.resetTestingModule();
    expect((await render(detail())).drawer.stillToCancelOnIkas()).toBe(false);
  });

  it('dismisses the duplicate warning and brings it back, telling the list each time', async () => {
    const { drawer, dismiss, changed } = await render();

    await drawer.dismissDuplicate(true);
    await drawer.dismissDuplicate(false);

    expect(dismiss.mock.calls).toEqual([
      [7, { id: 7, dismissed: true }],
      [7, { id: 7, dismissed: false }],
    ]);
    expect(changed).toHaveBeenCalledTimes(2);
  });

  // The one button says what a tap will do: "Bu mükerrer değil" on a warning still shown, the way back on one dismissed.
  it('offers to dismiss a shown duplicate warning, and to restore a dismissed one', async () => {
    expect((await render(detail())).drawer.duplicateAnswer()).toEqual({
      dismissed: true,
      label: 'orderTracking.duplicate.dismiss',
      icon: 'pi pi-check',
    });
    TestBed.resetTestingModule();
    expect(
      (
        await render(detail({ duplicateDismissedAt: '2026-10-26T10:00:00Z' }))
      ).drawer.duplicateAnswer(),
    ).toEqual({
      dismissed: false,
      label: 'orderTracking.duplicate.restore',
      icon: 'pi pi-undo',
    });
  });
});
