import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, input, model, NO_ERRORS_SCHEMA, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import type { TrackedOrderDetailDto, TrackedOrderLineDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PhonePipe } from '@shared/phone';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { Tag } from 'primeng/tag';
import { firstValueFrom, NEVER, of, Subject, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { NO_STAGE } from '../stage-picker/stage-picker';
import { OrderDetail } from './order-detail';

/** The drawer's own methods and signals, which its template reaches and a spec has to as well. */
interface Internals {
  deleteCall(call: { id: number }): void;
  eventLabel(event: { kind: string; detail: string | null }): string;
  reopen(web: boolean): void;
  dismissDuplicate(dismissed: boolean): Promise<void>;
  followEdit(event: MouseEvent, orderId: number): void;
  pickedStage(line: Pick<TrackedOrderLineDto, 'stageId' | 'stageName'>): number | null;
  setStage(line: TrackedOrderLineDto, picked: number | null): Promise<void>;
}

type Confirm = (operation: () => Observable<unknown>, options: { message: string }) => void;

const detail = (over: Partial<TrackedOrderDetailDto> = {}): TrackedOrderDetailDto =>
  ({
    order: {
      id: 7,
      number: 1006,
      status: 'Open',
      channelStatus: null,
      duplicates: [],
      markedUpdatedAt: null,
    },
    isManual: false,
    duplicateDismissedAt: null,
    ...over,
  }) as unknown as TrackedOrderDetailDto;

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

/** The cancel dialog, standing in for the real one: what the drawer hands it and hears from it. */
@Component({ selector: 'app-order-cancel-dialog', template: '' })
class CancelDialogStub {
  readonly visible = model(false);
  readonly orderId = input<number>();
  readonly reasons = input<readonly string[]>([]);
  readonly web = input(false);
  readonly saved = output<void>();
}

/** The call-back day's dialog, standing in for the real one: what the drawer opens it on. */
@Component({ selector: 'app-order-call-back-dialog', template: '' })
class CallBackDialogStub {
  readonly visible = model(false);
  readonly orderId = input<number>();
  readonly callBackOn = input<string | null>(null);
  readonly callBackNote = input<string | null>(null);
  readonly saved = output<void>();
}

/** The comparison dialog, standing in for the real one: whether it is open, and on which order. */
@Component({ selector: 'app-order-compare-dialog', template: '' })
class CompareDialogStub {
  readonly visible = model(false);
  readonly current = input<TrackedOrderDetailDto>();
}

/**
 * The stage picker, standing in for the real one with its contract: `value` is a model, which takes what is picked before
 * it says so, and `disabled` an input.
 */
@Component({ selector: 'app-stage-picker', template: '' })
class StagePickerStub {
  readonly value = model<number | null>(null);
  readonly disabled = input(false);
}

/** What the drawer asks of the server, so a spec can answer it: the order read, and a piece's stage set. */
interface Fakes {
  getTrackedOrder?: (id: number) => Observable<TrackedOrderDetailDto>;
  setTrackedOrderLineStage?: (
    orderId: number,
    lineId: number,
    body: { stageId: number | null },
  ) => Observable<unknown>;
}

/**
 * `drawn`: the drawer's own template, with the duplicate row and the comparison as stand-ins and every other child left
 * unknown — for what the drawer wires between them. Otherwise none: what the drawer draws is its children's specs'
 * business, and the spec is its logic alone.
 */
async function render(held = detail(), drawn = false, fakes: Fakes = {}) {
  const confirm = vi.fn<Confirm>();
  const dismiss = vi.fn<(id: number, body: unknown) => Observable<undefined>>(() => of(undefined));
  const reopenApi = vi.fn<(id: number) => Observable<undefined>>(() => of(undefined));

  const deleteCall = vi.fn<(orderId: number, callId: number) => Observable<undefined>>(() =>
    of(undefined),
  );
  const setLineStage = vi.fn(fakes.setTrackedOrderLineStage ?? (() => of(undefined)));
  TestBed.overrideComponent(
    OrderDetail,
    drawn
      ? {
          set: {
            imports: [
              CurrencyPipe,
              DatePipe,
              PhonePipe,
              DuplicatesRowStub,
              CancelDialogStub,
              CallBackDialogStub,
              CompareDialogStub,
              StagePickerStub,
              Tag,
            ],
            schemas: [NO_ERRORS_SCHEMA],
          },
        }
      : { set: { imports: [], template: '' } },
  );
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: OrderTrackingService,
        useValue: {
          getTrackedOrder: fakes.getTrackedOrder ?? (() => of(held)),
          setTrackedOrderLineStage: setLineStage,
          cancelTrackedOrder: () => of(undefined),
          reopenTrackedOrder: reopenApi,
          dismissTrackedOrderDuplicate: dismiss,
          deleteTrackedOrderCall: deleteCall,
        },
      },
      {
        provide: ConfirmDialogHelper,
        useValue: { confirmAction: confirm, confirmDelete: confirm },
      },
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
    setLineStage,
    changed,
  };
}

/** A cancelled order the drawer draws whole: what its template reads, with the cancel's own facts set by the case. */
const cancelledOrder = (over: Record<string, unknown> = {}, order: Record<string, unknown> = {}) =>
  detail({
    isManual: false,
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
      channelStatus: 'Open',
      hasChannelConflict: false,
      hasDhlConflict: false,
      ...order,
    },
  } as Partial<TrackedOrderDetailDto>);

/** The buttons that take a cancel back — by their words, which are the keys here. */
const reopenButtons = (root: HTMLElement) =>
  [...root.querySelectorAll('button')].filter(
    (button) => button.textContent?.trim() === 'orderTracking.detail.reopen',
  );

describe('OrderDetail', () => {
  // The cancel is the dialog's: it asks for one of the tenant's reasons, and the drawer hands it the list, the order and the
  // channel — a web order's cancel is still to be made in ikas, which the dialog says.
  it("opens the cancel dialog from the cancel button, handing it the tenant's reasons and the order", async () => {
    const open = cancelledOrder({ isManual: false }, { status: 'Open' });
    const { fixture } = await render(open, true);
    // A reason turned off is not offered for a new cancel: only the ones in use.
    fixture.componentRef.setInput('noteChoices', {
      cancelReasons: [
        { id: 1, name: 'Müşteri vazgeçti', isActive: true },
        { id: 2, name: 'Ödeme gelmedi', isActive: true },
        { id: 3, name: 'Eski neden', isActive: false },
      ],
    });
    fixture.detectChanges();
    const dialog = fixture.debugElement.query(By.directive(CancelDialogStub))
      .componentInstance as CancelDialogStub;

    expect(dialog.visible()).toBe(false);
    expect(dialog.reasons()).toEqual(['Müşteri vazgeçti', 'Ödeme gelmedi']);
    expect(dialog.orderId()).toBe(7);
    expect(dialog.web()).toBe(true);

    const root: HTMLElement = fixture.nativeElement;
    const cancel = [...root.querySelectorAll('button')].find(
      (button) => button.textContent?.trim() === 'orderTracking.detail.cancel',
    );
    cancel!.click();
    fixture.detectChanges();

    expect(dialog.visible()).toBe(true);
  });

  it('tells the dialog a typed order has no ikas to cancel in', async () => {
    const typed = cancelledOrder({ isManual: true }, { status: 'Open', channelStatus: null });
    const { fixture } = await render(typed, true);

    const dialog = fixture.debugElement.query(By.directive(CancelDialogStub))
      .componentInstance as CancelDialogStub;

    expect(dialog.web()).toBe(false);
  });

  // The dialog cancelled it: the drawer reads the order again, and the list is told.
  it('tells the list once the dialog has cancelled the order', async () => {
    const { fixture, changed } = await render(cancelledOrder({}, { status: 'Open' }), true);
    const dialog = fixture.debugElement.query(By.directive(CancelDialogStub))
      .componentInstance as CancelDialogStub;

    dialog.saved.emit();

    expect(changed).toHaveBeenCalledTimes(1);
  });
  // The words say where the order stands after, and the server is asked only once the tenant has confirmed.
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
    // A conflict is cancelled here while ikas has not cancelled the order. Red once its parcel has left, amber while it is
    // only the cancel in ikas still to be made; the reopen sits beside it, and the foot offers no second one.
    const severityOf = (root: HTMLElement) =>
      (
        root.querySelector('[data-testid="channel-conflict"] p-message') as unknown as {
          severity: string;
        }
      ).severity;

    it('says a parcel that has left in red, with its reopen button beside it', async () => {
      const held = cancelledOrder({}, { channelStatus: 'Shipped', hasChannelConflict: true });
      const { fixture, confirm } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      const conflict = root.querySelector('[data-testid="channel-conflict"]')!;
      expect(conflict.textContent).toContain('orderTracking.conflict.message');
      expect(
        conflict.querySelector('app-explain[key="orderTracking.conflict.explain"]'),
      ).not.toBeNull();
      expect(severityOf(root)).toBe('error');

      const buttons = reopenButtons(root);
      expect(buttons).toHaveLength(1);
      expect(conflict.contains(buttons[0]!)).toBe(true);
      buttons[0]!.click();
      expect(confirm.mock.calls[0]![1].message).toBe('orderTracking.detail.reopenMessage');
    });

    it('says a cancel still to be made in ikas in amber, with the same reopen button and no second one', async () => {
      const held = cancelledOrder({}, { channelStatus: 'Open', hasChannelConflict: true });
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      expect(root.querySelector('[data-testid="channel-conflict"]')!.textContent).toContain(
        'orderTracking.conflict.message',
      );
      expect(severityOf(root)).toBe('warn');
      expect(reopenButtons(root)).toHaveLength(1);
    });

    // A web order whose ikas status is not read yet is flagged all the same: the cancel there is not known to be made.
    it("says so, without naming a status, when ikas's status is not read yet", async () => {
      const held = cancelledOrder({}, { channelStatus: null, hasChannelConflict: true });
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      const text = root.querySelector('[data-testid="channel-conflict"]')!.textContent;
      expect(text).toContain('orderTracking.conflict.messageUnread');
      expect(severityOf(root)).toBe('warn');
    });

    // A return the panel holds and ikas has not recorded is a conflict too: amber whatever ikas shows (the parcel is
    // back), worded as a return, and with no reopen — only a cancel is taken back.
    it('says a return ikas has not recorded in amber, as a return, with no reopen button', async () => {
      const held = cancelledOrder(
        { canReopen: false },
        { status: 'Returned', channelStatus: 'Delivered', hasChannelConflict: true },
      );
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      expect(root.querySelector('[data-testid="channel-conflict"]')!.textContent).toContain(
        'orderTracking.conflict.messageReturned',
      );
      expect(severityOf(root)).toBe('warn');
      expect(reopenButtons(root)).toHaveLength(0);
    });

    it("says a return without naming a status when ikas's status is not read yet", async () => {
      const held = cancelledOrder(
        { canReopen: false },
        { status: 'Returned', channelStatus: null, hasChannelConflict: true },
      );
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      expect(root.querySelector('[data-testid="channel-conflict"]')!.textContent).toContain(
        'orderTracking.conflict.messageReturnedUnread',
      );
    });
    // Every cancelled order holds a reason — one of the tenant's list, or ikas's — and says it under the tags, with the note
    // the tenant wrote beside it.
    it('says why the order was cancelled, and says nothing of one on an order nobody cancelled', async () => {
      const cancelledHere = await render(
        cancelledOrder({}, { cancelReason: 'Müşteri vazgeçti', cancelNote: 'Telefonda söyledi' }),
        true,
      );
      const root: HTMLElement = cancelledHere.fixture.nativeElement;
      const reason = root.querySelector('[data-testid="cancel-reason"]');
      expect(reason?.textContent).toContain('orderTracking.detail.cancelReason');
      expect(reason?.textContent).toContain('Müşteri vazgeçti');
      expect(root.querySelector('[data-testid="cancel-note"]')?.textContent).toContain(
        'Telefonda söyledi',
      );

      TestBed.resetTestingModule();
      const noNote = await render(
        cancelledOrder({}, { cancelReason: "ikas'ta iptal edildi", cancelNote: null }),
        true,
      );
      const plain: HTMLElement = noNote.fixture.nativeElement;
      expect(plain.querySelector('[data-testid="cancel-reason"]')).not.toBeNull();
      expect(plain.querySelector('[data-testid="cancel-note"]')).toBeNull();

      TestBed.resetTestingModule();
      const open = await render(cancelledOrder({}, { status: 'Open', cancelReason: null }), true);
      expect(
        (open.fixture.nativeElement as HTMLElement).querySelector('[data-testid="cancel-reason"]'),
      ).toBeNull();
    });
    // ikas has it returned: nothing is left to cancel there, so no conflict — only the foot's reopen and "why not delete".
    it('flags no conflict when ikas has the order returned, and offers the reopen and the why-not-delete at the foot', async () => {
      const { fixture } = await render(cancelledOrder({}, { channelStatus: 'Returned' }), true);
      const root: HTMLElement = fixture.nativeElement;

      expect(root.querySelector('[data-testid="channel-conflict"]')).toBeNull();
      expect(reopenButtons(root)).toHaveLength(1);
      expect(root.querySelector('app-explain[key="orderTracking.help.noDelete"]')).not.toBeNull();
    });
    // A typed order the owner may delete: the delete button, and nothing to explain.
    it('offers the owner the delete of a typed order, and explains nothing', async () => {
      const held = cancelledOrder({ isManual: true, canDelete: true }, { channelStatus: null });
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;

      const labels = [...root.querySelectorAll('button')].map((button) =>
        button.textContent?.trim(),
      );
      expect(labels).toContain('orderTracking.detail.delete');
      expect(root.querySelector('app-explain[key="orderTracking.help.noDelete"]')).toBeNull();
    });

    // A DHL parcel is a conflict of its own, whichever channel the order came by: a block of its own, red, worded by the
    // parcel — a typed order has no ikas status to name — and never the ikas block.
    it('says a cancelled order holding a DHL parcel is red in a block of its own, and names the parcel', async () => {
      const held = cancelledOrder(
        {},
        {
          channel: 'WhatsApp',
          channelStatus: null,
          hasDhlConflict: true,
          carrierStep: 'Undelivered',
          dhlParcelId: 3,
        },
      );
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;
      const conflict = root.querySelector('[data-testid="dhl-conflict"]');

      expect(conflict?.textContent).toContain('orderTracking.dhlConflict.message');
      expect(
        conflict?.querySelector('app-explain[key="orderTracking.dhlConflict.explain"]'),
      ).not.toBeNull();
      // The message is a stand-in element here, so its severity is the property the template bound.
      expect((conflict?.querySelector('p-message') as unknown as { severity: string }).severity).toBe('error');
      expect(root.querySelector('[data-testid="channel-conflict"]')).toBeNull();
      // Its reopen sits beside it, and the foot offers no second one.
      expect(reopenButtons(root)).toHaveLength(1);
      expect(conflict!.contains(reopenButtons(root)[0]!)).toBe(true);
    });

    // The parcel DHL brought back is no parcel to stop: amber, and said so — the match is all that is left to take off.
    it('words a cancelled order whose DHL parcel came back as amber, with no parcel to stop', async () => {
      const held = cancelledOrder(
        {},
        {
          channelStatus: null,
          hasDhlConflict: true,
          carrierStep: 'Returned',
          dhlParcelId: 3,
        },
      );
      const { fixture } = await render(held, true);
      const conflict = (fixture.nativeElement as HTMLElement).querySelector(
        '[data-testid="dhl-conflict"]',
      );

      expect(conflict?.textContent).toContain('orderTracking.dhlConflict.messageReturned');
      expect(
        (conflict?.querySelector('p-message') as unknown as { severity: string }).severity,
      ).toBe('warn');
    });

    // Two questions, two blocks: a web order cancelled here that ikas still has shipped, and whose DHL parcel is out too.
    // Each says its own thing; the one reopen button is drawn once, in the first block.
    it('draws the ikas block and the DHL block both when the order is in both, with one reopen button', async () => {
      const held = cancelledOrder(
        {},
        {
          channelStatus: 'Shipped',
          hasChannelConflict: true,
          hasDhlConflict: true,
          carrierStep: 'Undelivered',
          dhlParcelId: 3,
        },
      );
      const { fixture } = await render(held, true);
      const root: HTMLElement = fixture.nativeElement;
      const ikas = root.querySelector('[data-testid="channel-conflict"]');
      const dhl = root.querySelector('[data-testid="dhl-conflict"]');

      expect(ikas?.textContent).toContain('orderTracking.conflict.message');
      expect(ikas?.textContent).not.toContain('orderTracking.dhlConflict');
      expect(dhl?.textContent).toContain('orderTracking.dhlConflict.message');
      expect(reopenButtons(root)).toHaveLength(1);
      expect(ikas!.contains(reopenButtons(root)[0]!)).toBe(true);
    });

    // The gap between what the order's box expected at the door and what DHL collected, with DHL's own sentence: the one
    // place a tied order tells it once the Kargolar list's red tag is gone.
    it('shows the door gap of the order’s DHL parcel, and nothing for a parcel without one', async () => {
      const delivered = {
        status: 'Delivered',
        carrierStep: 'Delivered',
        carrierStatusText: 'Teslim Edildi',
        dhlParcelId: 3,
      };
      const withGap = cancelledOrder(
        { canReopen: false, dhlDoorGap: { dhl: 0, orders: 1259 } },
        delivered,
      );
      const { fixture } = await render(withGap, true);
      expect(
        (fixture.nativeElement as HTMLElement).querySelector('app-dhl-door-gap'),
      ).not.toBeNull();

      TestBed.resetTestingModule();
      const without = await render(
        cancelledOrder({ canReopen: false, dhlDoorGap: null }, delivered),
        true,
      );
      expect(
        (without.fixture.nativeElement as HTMLElement).querySelector('app-dhl-door-gap'),
      ).toBeNull();
    });

    // ikas cancelled it too: reopened here, the sync would cancel it again — so the drawer does not offer it.
    it('offers no reopen of an order ikas cancelled too', async () => {
      const held = cancelledOrder({ canReopen: false }, { channelStatus: 'Cancelled' });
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

  describe('the call-back plan', () => {
    /** An open order holding a call-back day, drawn whole. */
    const planned = (note: string | null) =>
      detail({
        calls: [],
        events: [],
        copies: [],
        source: null,
        customerReturnCount: 0,
        order: {
          ...detail().order,
          lines: [],
          callBackOn: '2026-11-02',
          callBackInDays: 3,
          callBackNote: note,
        },
      } as Partial<TrackedOrderDetailDto>);

    // The day's own words sit in the plan's box with the day and its buttons — never among the calls, where they would read
    // as one that was made; no words, no line.
    it('says the note in the plan\'s own box, with the day and its two buttons, and nothing when it has none', async () => {
      const withNote = await render(planned('Maaş yatınca arayın'), true);
      const root: HTMLElement = withNote.fixture.nativeElement;
      const plan = root.querySelector('[data-testid="call-back-plan"]')!;

      expect(plan.querySelector('app-call-back-day')).not.toBeNull();
      expect(plan.querySelector('[data-testid="call-back-note"]')?.textContent).toContain(
        'orderTracking.call.noteLabel',
      );
      expect(plan.querySelector('[data-testid="call-back-note"]')?.textContent).toContain(
        'Maaş yatınca arayın',
      );
      expect([...plan.querySelectorAll('button')].map((b) => b.textContent?.trim())).toEqual([
        'orderTracking.call.changeDay',
        'orderTracking.call.removeDay',
      ]);
      expect(
        root.querySelector('[aria-labelledby="order-calls"] [data-testid="call-back-note"]'),
      ).toBeNull();

      TestBed.resetTestingModule();
      const without = await render(planned(null), true);
      expect(
        (without.fixture.nativeElement as HTMLElement).querySelector('[data-testid="call-back-note"]'),
      ).toBeNull();
    });

    // No day: the box says so and offers the one button, "Gün koy" — no remove for what is not there.
    it('offers only "set a day" when there is none', async () => {
      const none = detail({
        calls: [],
        events: [],
        copies: [],
        source: null,
        customerReturnCount: 0,
        order: { ...detail().order, lines: [], callBackOn: null, callBackInDays: null, callBackNote: null },
      } as Partial<TrackedOrderDetailDto>);
      const { fixture } = await render(none, true);
      const plan = (fixture.nativeElement as HTMLElement).querySelector('[data-testid="call-back-plan"]')!;

      expect(plan.textContent).toContain('orderTracking.call.noPlan');
      expect([...plan.querySelectorAll('button')].map((b) => b.textContent?.trim())).toEqual([
        'orderTracking.call.setDay',
      ]);
    });

    // "Değiştir" opens on the day and the words it holds, so a moved day keeps its reason unless the tenant rewrites it.
    it('opens the day dialog on the order\'s day and its note', async () => {
      const { fixture } = await render(planned('Maaş yatınca arayın'), true);
      const dialog = fixture.debugElement.query(By.directive(CallBackDialogStub))
        .componentInstance as CallBackDialogStub;

      expect(dialog.orderId()).toBe(7);
      expect(dialog.callBackOn()).toBe('2026-11-02');
      expect(dialog.callBackNote()).toBe('Maaş yatınca arayın');
    });

    // The server writes the day, then — after a space — the note: the step says both, and a note with dashes and digits
    // in it is still only a note.
    it('words a call-back step with the day and, after it, the note beside it', async () => {
      const { drawer } = await render();

      expect(drawer.eventLabel({ kind: 'CallBackSet', detail: '2026-11-02' })).toBe(
        'orderTracking.event.CallBackSet',
      );
      expect(
        drawer.eventLabel({ kind: 'CallBackSet', detail: '2026-11-02 Pazartesi 10-12 arası arayın' }),
      ).toBe('orderTracking.event.CallBackSet: Pazartesi 10-12 arası arayın');
    });

    // DHL's step travels as `{step}|{sentence}`: the step is worded first, DHL's own sentence follows as what it said, and a
    // step with no sentence is still said.
    it('words a DHL parcel step by its name, with the sentence DHL wrote after it', async () => {
      const { drawer } = await render();

      expect(
        drawer.eventLabel({ kind: 'DhlParcelTaken', detail: 'Undelivered|Alıcı adreste yoktu' }),
      ).toBe(
        'orderTracking.event.DhlParcelTaken: orderTracking.carrierStep.Undelivered · Alıcı adreste yoktu',
      );
      expect(drawer.eventLabel({ kind: 'DhlParcelTaken', detail: 'InTransit|' })).toBe(
        'orderTracking.event.DhlParcelTaken: orderTracking.carrierStep.InTransit',
      );
      expect(drawer.eventLabel({ kind: 'DhlParcelDropped', detail: null })).toBe(
        'orderTracking.event.DhlParcelDropped',
      );
    });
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

describe('OrderDetail — "Güncelle"', () => {
  /** A click on the edit link: plain, or with the key or button that leaves the link to the browser. */
  const click = (init: MouseEventInit = {}) => new MouseEvent('click', { bubbles: true, ...init });

  // The host leaves a way back before the router takes the page away, so Back opens this drawer again.
  it('tells the host it is about to leave, on a plain click', async () => {
    const { fixture, drawer } = await render();
    const editOpened = vi.fn();
    fixture.componentInstance.editOpened.subscribe(editOpened);

    drawer.followEdit(click(), 7);

    expect(editOpened).toHaveBeenCalledTimes(1);
    expect(editOpened).toHaveBeenCalledWith(7);
  });

  it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { button: 1 }])(
    'says nothing when %o leaves the link to the browser, which opens a tab',
    async (init) => {
      const { fixture, drawer } = await render();
      const editOpened = vi.fn();
      fixture.componentInstance.editOpened.subscribe(editOpened);

      drawer.followEdit(click(init), 7);

      expect(editOpened).not.toHaveBeenCalled();
    },
  );

  it('says nothing where the link opens a new tab: the host stays as it is', async () => {
    const { fixture, drawer } = await render();
    fixture.componentRef.setInput('inNewTab', true);
    const editOpened = vi.fn();
    fixture.componentInstance.editOpened.subscribe(editOpened);

    drawer.followEdit(click(), 7);

    expect(editOpened).not.toHaveBeenCalled();
  });
});

describe('OrderDetail — a piece\'s stage', () => {
  /** An order of one piece at "P18", drawn whole, standing where the case says; `piece` changes the piece. */
  const onePiece = (status: string, piece: Record<string, unknown> = {}) =>
    cancelledOrder(
      {},
      {
        status,
        cancelReason: null,
        lines: [
          {
            id: 31,
            productName: 'Harf Kolye',
            quantity: 1,
            fulfilment: null,
            personalization: null,
            choices: [],
            fontByImage: false,
            imageUrl: null,
            stageId: 4,
            stageName: 'P18',
            stageSetAt: '2026-10-18T09:00:00Z',
            ...piece,
          },
        ],
      },
    );

  /** The drawer's one picker: a piece's stage. */
  const picker = (root: HTMLElement) => root.querySelector('app-stage-picker');

  // A parcel that has left may still hold the stage its piece was last given, and the tenant sets it right.
  it.each(['Open', 'Shipped', 'Delivered', 'Returned'])(
    'offers the stage picker on an order that is %s',
    async (status) => {
      const { fixture } = await render(onePiece(status), true);

      expect(picker(fixture.nativeElement)).not.toBeNull();
    },
  );

  // A cancelled order's pieces are not made any more: its stage is read, never moved.
  it('shows a cancelled order\'s stage as text, with no picker', async () => {
    const { fixture } = await render(onePiece('Cancelled'), true);
    const root: HTMLElement = fixture.nativeElement;

    expect(picker(root)).toBeNull();
    expect(root.textContent).toContain('P18');
  });

  // The owner deleted the stage: the piece keeps its name and the day, grey, and the picker stays to give it another.
  it("shows a deleted stage's name as a grey tag beside the picker", async () => {
    // Fails if: the drawer reads a deleted stage's piece as having none.
    const gone = { stageId: null, stageName: '03/11 PUNTA', stageSetAt: '2026-11-03T12:00:00Z' };
    const { fixture } = await render(onePiece('Open', gone), true);
    const root: HTMLElement = fixture.nativeElement;

    const tag = [...root.querySelectorAll('p-tag')].find((chip) =>
      chip.textContent?.includes('03/11 PUNTA'),
    );
    expect(tag).toBeDefined();
    expect(tag!.outerHTML).toContain('p-tag-secondary');
    expect(tag!.parentElement!.textContent).toContain('03.11');
    expect(picker(root)).not.toBeNull();
    // Fails if: the template draws the "Bu aşamada" line for a deleted stage, saying the piece is in a stage it is not in.
    expect(root.textContent).not.toContain('orderTracking.detail.stageSince');
  });

  // A piece standing on a stage shows it in the picker, not as a second tag beside it, and says since when it stands there.
  it('draws no tag for a piece that stands on a stage, and says since when', async () => {
    // Fails if: the grey tag is drawn for every piece with a name, not only one whose stage is gone.
    const { fixture } = await render(onePiece('Open'), true);
    const root: HTMLElement = fixture.nativeElement;

    const tags = [...root.querySelectorAll('p-tag')];
    expect(tags.some((chip) => chip.textContent?.includes('P18'))).toBe(false);
    // Fails if: the "Bu aşamada" line is hidden for a piece that does stand on its stage.
    expect(root.textContent).toContain('orderTracking.detail.stageSince');
  });

  // A piece on a stage is that stage; one on none is "no stage yet"; one whose stage was deleted has nothing picked, as its
  // name is only text.
  it('reads a piece on a stage as that stage, one with none as "no stage yet", one on a deleted stage as nothing picked', async () => {
    // Fails if: a deleted stage's piece reads as "Aşama verilmemiş".
    const { drawer } = await render();

    expect(drawer.pickedStage({ stageId: 4, stageName: 'P18' })).toBe(4);
    expect(drawer.pickedStage({ stageId: null, stageName: null })).toBe(NO_STAGE);
    expect(drawer.pickedStage({ stageId: null, stageName: '03/11 PUNTA' })).toBeNull();
  });

  it('clears a piece\'s stage when "no stage yet" is picked', async () => {
    // Fails if: 0 is sent to the server as a stage id.
    const held = onePiece('Open');
    const { drawer, setLineStage } = await render(held);

    await drawer.setStage(held.order.lines[0], NO_STAGE);

    expect(setLineStage).toHaveBeenCalledWith(7, 31, { stageId: null });
  });

  // The picker's value is a model: it has taken a stage before it says so, so a move the server refuses must put it back.
  it.each([
    { name: 'a piece on a stage', piece: {}, picked: 9, real: 4 },
    {
      name: 'a piece on a deleted stage, given none',
      piece: { stageId: null, stageName: '03/11 PUNTA' },
      picked: NO_STAGE,
      real: null,
    },
  ])(
    'shows $name the stage it really has when the server refuses the move',
    async ({ piece, picked, real }) => {
      // Fails if: a refused move leaves the picker on the stage the server did not take.
      const answer = new Subject<undefined>();
      let reads = 0;
      const { fixture } = await render(onePiece('Open', piece), true, {
        // The order is read once; a read after the refusal never answers, as with a network that is down — so only the
        // drawer's own revert can put the picker back.
        getTrackedOrder: () => (reads++ ? NEVER : of(onePiece('Open', piece))),
        setTrackedOrderLineStage: () => answer,
      });
      const stub = fixture.debugElement.query(By.directive(StagePickerStub))
        .componentInstance as StagePickerStub;
      expect(stub.value()).toBe(real);

      stub.value.set(picked);
      fixture.detectChanges();
      answer.error(new Error('refused'));

      await vi.waitFor(() => {
        fixture.detectChanges();
        expect(stub.value()).toBe(real);
      });
    },
  );
});
