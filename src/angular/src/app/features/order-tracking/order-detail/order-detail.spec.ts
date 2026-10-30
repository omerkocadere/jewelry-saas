import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, input, model, NO_ERRORS_SCHEMA, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PhonePipe } from '@shared/phone';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderDetail } from './order-detail';

/** The drawer's own methods and signals, which its template reaches and a spec has to as well. */
interface Internals {
  deleteCall(call: { id: number }): void;
  cancel(web: boolean): void;
  reopen(web: boolean): void;
  dismissDuplicate(dismissed: boolean): Promise<void>;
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

/** The duplicate row, standing in for the real one: what the drawer binds to it and hears from it. */
@Component({ selector: 'app-order-duplicates-panel', template: '' })
class DuplicatesRowStub {
  readonly duplicates = input<unknown>();
  readonly dismissedAt = input<unknown>();
  readonly busy = input(false);
  readonly answering = input(false);
  readonly opened = output<number>();
  readonly answered = output<boolean>();
  readonly compared = output<void>();
}

/** The comparison dialog, standing in for the real one: whether it is open, and on which order. */
@Component({ selector: 'app-order-compare-dialog', template: '' })
class CompareDialogStub {
  readonly visible = model(false);
  readonly current = input<TrackedOrderDetailDto>();
}

/**
 * `drawn`: the drawer's own template, with the duplicate row and the comparison as stand-ins and every other child left
 * unknown — for what the drawer wires between them. Otherwise none: what the drawer draws is its children's specs'
 * business, and the spec is its logic alone.
 */
async function render(held = detail(), drawn = false) {
  const confirm = vi.fn<Confirm>();
  const dismiss = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  const reopenApi = vi.fn<(id: number) => Observable<undefined>>(() => of(undefined));
  const deleteCall = vi.fn<(orderId: number, callId: number) => Observable<undefined>>(() => of(undefined));
  TestBed.overrideComponent(
    OrderDetail,
    drawn
      ? {
          set: {
            imports: [CurrencyPipe, DatePipe, PhonePipe, DuplicatesRowStub, CompareDialogStub],
            schemas: [NO_ERRORS_SCHEMA],
          },
        }
      : { set: { imports: [], template: '' } },
  );
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrder: () => of(held),
          cancelTrackedOrder: () => of(undefined),
          reopenTrackedOrder: reopenApi,
          dismissTrackedOrderDuplicate: dismiss,
          deleteTrackedOrderCall: deleteCall,
        },
      },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: confirm, confirmDelete: confirm } },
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
  fixture.detectChanges();
  return {
    fixture,
    drawer: fixture.componentInstance as unknown as Internals,
    confirm,
    dismiss,
    reopenApi,
    deleteCall,
    changed,
  };
}

/** A cancelled order the drawer draws whole: what its template reads, with the cancel's own facts set by the case. */
const cancelledOrder = (over: Record<string, unknown> = {}, order: Record<string, unknown> = {}) =>
  detail({
    isManual: false,
    channelStatus: 'Open',
    calls: [],
    events: [],
    copies: [],
    source: null,
    customerReturnCount: 0,
    canReopen: true,
    canDelete: false,
    ...over,
    order: {
      ...detail().order,
      lines: [],
      status: 'Cancelled',
      hasChannelConflict: false,
      ...order,
    },
  } as Partial<TrackedOrderDetailDto>);

/** The buttons that take a cancel back — by their words, which are the keys here. */
const reopenButtons = (root: HTMLElement) =>
  [...root.querySelectorAll('button')].filter(
    (button) => button.textContent?.trim() === 'orderTracking.detail.reopen',
  );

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

  // A conflict — cancelled here, ikas's parcel has left — is past "cancel it in ikas too": its own message speaks instead.
  it('keeps the cancel-in-ikas notice away from an order in conflict', async () => {
    const held = cancelledOrder({ channelStatus: 'Shipped' }, { hasChannelConflict: true });

    expect((await render(held)).drawer.stillToCancelOnIkas()).toBe(false);
  });

  // The words say where the order stands after, and the server is asked only once the shop has confirmed.
  it('asks before reopening an order, and reopens it on the confirmation', async () => {
    const { drawer, confirm, reopenApi } = await render(cancelledOrder());

    drawer.reopen(true);
    drawer.reopen(false);

    const [web, typed] = confirm.mock.calls.map(([, options]) => options.message);
    expect(web).toBe('orderTracking.detail.reopenMessage');
    expect(typed).toBe('orderTracking.detail.reopenTypedMessage');
    expect(reopenApi).not.toHaveBeenCalled();

    await firstValueFrom(confirm.mock.calls[0]![0]());
    expect(reopenApi).toHaveBeenCalledWith(7);
  });

  describe('drawn: a cancelled order', () => {
    // The conflict has its own button beside it; the foot of the drawer must not offer a second one.
    it('says the conflict with its reopen button beside it, and no cancel-in-ikas notice', async () => {
      const held = cancelledOrder({ channelStatus: 'Shipped' }, { hasChannelConflict: true });
      const { fixture, confirm } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      const conflict = root.querySelector('[data-testid="channel-conflict"]')!;
      expect(conflict.textContent).toContain('orderTracking.conflict.message');
      expect(
        conflict.querySelector('app-explain[key="orderTracking.conflict.explain"]'),
      ).not.toBeNull();
      expect(root.querySelector('app-explain[key="orderTracking.help.cancelOnIkas"]')).toBeNull();

      const buttons = reopenButtons(root);
      expect(buttons).toHaveLength(1);
      expect(conflict.contains(buttons[0]!)).toBe(true);
      buttons[0]!.click();
      expect(confirm.mock.calls[0]![1].message).toBe('orderTracking.detail.reopenMessage');
    });

    // Still open in ikas: only the notice, with the "?" that says why — and the foot's own reopen and "why not delete".
    it('says it is still to be cancelled in ikas, and offers the reopen and the why-not-delete at the foot', async () => {
      const { fixture } = await render(cancelledOrder(), true);
      const root: HTMLElement = fixture.nativeElement;

      expect(root.querySelector('[data-testid="channel-conflict"]')).toBeNull();
      expect(
        root.querySelector('app-explain[key="orderTracking.help.cancelOnIkas"]'),
      ).not.toBeNull();
      expect(reopenButtons(root)).toHaveLength(1);
      expect(root.querySelector('app-explain[key="orderTracking.help.noDelete"]')).not.toBeNull();
    });

    // A typed order the owner may delete: the delete button, and nothing to explain.
    it('offers the owner the delete of a typed order, and explains nothing', async () => {
      const held = cancelledOrder({ isManual: true, channelStatus: null, canDelete: true });
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      const labels = [...root.querySelectorAll('button')].map((button) =>
        button.textContent?.trim(),
      );
      expect(labels).toContain('orderTracking.detail.delete');
      expect(root.querySelector('app-explain[key="orderTracking.help.noDelete"]')).toBeNull();
      expect(root.querySelector('app-explain[key="orderTracking.help.cancelOnIkas"]')).toBeNull();
    });

    // ikas cancelled it too: reopened here, the sync would cancel it again — so the drawer does not offer it.
    it('offers no reopen of an order ikas cancelled too', async () => {
      const held = cancelledOrder({ channelStatus: 'Cancelled', canReopen: false });
      const { fixture } = await render(held, true);

      expect(reopenButtons(fixture.nativeElement)).toHaveLength(0);
    });
  });

  // A call logged by mistake is taken out after a yes, and the list is told: its row may carry the call's last step.
  it('deletes a call after a confirmation, and tells the list', async () => {
    const { drawer, confirm, deleteCall, changed } = await render();

    drawer.deleteCall({ id: 31 });

    expect(confirm).toHaveBeenCalledTimes(1);
    const [operation, options] = confirm.mock.calls[0] as unknown as [
      () => Observable<unknown>,
      { message: string; onSuccess: () => void },
    ];
    expect(options.message).toBe('orderTracking.call.deleteMessage');
    expect(deleteCall).not.toHaveBeenCalled();

    await firstValueFrom(operation());
    options.onSuccess();

    expect(deleteCall).toHaveBeenCalledWith(7, 31);
    expect(changed).toHaveBeenCalledTimes(1);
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

  // "Karşılaştır" on the duplicate row opens the comparison on the order the drawer has read — the one the others are
  // laid beside.
  it('opens the comparison on the loaded order when the duplicate row asks for it', async () => {
    const held = detail({
      order: {
        ...detail().order,
        lines: [],
        duplicates: [{ id: 8, number: 1010, status: 'Open', orderedAt: '2026-10-21T09:00:00Z' }],
      },
      calls: [],
      events: [],
      copies: [],
      source: null,
      customerReturnCount: 0,
    } as Partial<TrackedOrderDetailDto>);
    const { fixture } = await render(held, true);
    const child = <T>(type: new (...args: never[]) => T): T =>
      fixture.debugElement.query((node) => node.componentInstance instanceof type)!
        .componentInstance as T;

    const compare = child(CompareDialogStub);
    expect(compare.visible()).toBe(false);
    child(DuplicatesRowStub).compared.emit();
    fixture.detectChanges();

    expect(compare.visible()).toBe(true);
    expect(compare.current()).toBe(held);
  });
});
