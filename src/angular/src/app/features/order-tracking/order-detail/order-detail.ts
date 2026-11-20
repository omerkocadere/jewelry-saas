import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type {
  OrderChoicesDto,
  TrackedOrderCallDto,
  TrackedOrderEventDto,
  TrackedOrderLineDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore, SessionStore } from '@core/state';
import {
  CLOSE_BUTTON_PROPS,
  ConfirmDialogHelper,
  DrawerEscape,
  DrawerScrollBlocker,
  injectModalHistory,
  runBusy,
  ToastHelper,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { PhonePipe } from '@shared/phone';
import { Explain, ImagePreview, LoadError, UserName } from '@shared/ui';
import { lastValueFrom, tap } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { DrawerModule } from 'primeng/drawer';
import { Tag } from 'primeng/tag';
import { TimelineModule } from 'primeng/timeline';
import { DhlDoorGap } from '../dhl-door-gap';
import { DuplicateIcon } from '../duplicate-icon';
import { OrderDuplicatesPanel } from './order-duplicates-panel';
import {
  CARRIER_STEPS,
  CARRIER_TAG_PT,
  carrierDay,
  carrierSaid,
  carrierSentence,
  carrierStepSeverity,
} from '../dhl-labels';
import {
  conflictIsUrgent,
  dhlConflictIsUrgent,
  kindSeverity,
  lineAttributes,
  ORDER_MARK_PT,
  statusSeverity,
} from '../order-labels';
import { CallBackDay } from '../call-back-day';
import { activeNames } from '../note-choices';
import { OrderCancelDialog } from './order-cancel-dialog';
import { OrderCallBackDialog, OrderCallDialog, OrderShipmentDialog } from './order-dialogs';
import { OrderCompareDialog } from './order-compare-dialog';
import { OrderNotesPanel } from './order-notes-panel';
import { OrderPaymentPanel } from './order-payment-panel';
import { NO_STAGE, StagePicker } from '../stage-picker/stage-picker';
import { OrderTermsPanel } from './order-terms-panel';

/**
 * One order in full, in a drawer over the list: who and where, every piece with its picture and what to
 * write on it, the production stage of each, the calls to the customer, and the order's timeline — who did
 * what, when.
 *
 * <p><b>Over the list, not a page of its own.</b> The tenant goes through its orders one after another —
 * open, move a piece on, close, the next — and the list keeps its filters and its place behind. A link
 * may still open one: `?order=` on the list (see `OrderList.order`), which is also what a row's number
 * opens in a second tab.</p>
 *
 * <p><b>Read whole, without scrolling, on a desk.</b> A wide panel in two columns: the order and its
 * pieces on the left, the calls and the timeline — which only grow — beside them. A phone stacks the
 * same, full width.</p>
 *
 * <p><b>A piece's stage is set where it is read</b>: the list beside each piece saves as it is picked, the
 * way a sheet's cell is filled in. "Sevke hazır" on one piece and "P18" on the other is the case it is for.</p>
 *
 * <p><b>Either channel is edited and cancelled here</b> (`TrackedOrder`): the form ("Güncelle"), the parcel
 * ("Kargo bilgisi"), the payment boxes. A web order so changed is marked "Güncellendi" by the server and ikas no longer
 * writes it back — said before each save on a web order not yet marked. A web order closed here, cancelled or returned,
 * is still to be closed in ikas: until ikas reports it (`order.channelStatus`) the drawer says "Çakışma"
 * (`order.hasChannelConflict`), amber while ikas has the order open and red once the parcel of a cancel has left
 * (`conflictIsUrgent`), and offers "Siparişi geri aç" for a cancel, as every cancelled order does but one ikas cancelled
 * too (`canReopen`). The tenant's own decisions — the
 * ship-after date, urgency, the mark, its notes — are edited where they are read, never in a dialog over the drawer:
 * `OrderTermsPanel` for the first three, `OrderNotesPanel` for the notes.</p>
 *
 * <p><b>"Mükerrer olabilir"</b>: the other orders this one may duplicate open in this drawer, as the orders it is tied
 * to do; "Karşılaştır" lays them beside it (`OrderCompareDialog`); "Bu mükerrer değil" takes the order out of the rule,
 * and is taken back the same way.</p>
 */
@Component({
  selector: 'app-order-detail',
  imports: [
    ButtonDirective,
    CallBackDay,
    CurrencyPipe,
    DatePipe,
    DhlDoorGap,
    DrawerModule,
    DrawerEscape,
    DrawerScrollBlocker,
    DuplicateIcon,
    OrderDuplicatesPanel,
    Explain,
    ImagePreview,
    LoadError,
    Message,
    OrderCallBackDialog,
    OrderCallDialog,
    OrderCancelDialog,
    OrderCompareDialog,
    OrderNotesPanel,
    OrderPaymentPanel,
    OrderShipmentDialog,
    OrderTermsPanel,
    PhonePipe,
    RouterLink,
    StagePicker,
    Tag,
    TimelineModule,
    UserName,
  ],
  templateUrl: './order-detail.html',
})
export class OrderDetail {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly nav = inject(NavigationStore);
  /** Deleting an order loses its history: the owner's alone. */
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;
  protected readonly t = injectT();
  protected readonly statusSeverity = statusSeverity;
  protected readonly kindSeverity = kindSeverity;
  protected readonly carrierStepSeverity = carrierStepSeverity;
  protected readonly carrierSentence = carrierSentence;
  protected readonly carrierDay = carrierDay;
  protected readonly carrierTagPt = CARRIER_TAG_PT;
  protected readonly markPt = ORDER_MARK_PT;
  protected readonly conflictIsUrgent = conflictIsUrgent;
  protected readonly dhlConflictIsUrgent = dhlConflictIsUrgent;
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  /** The order on screen; null closes the drawer. */
  readonly orderId = model<number | null>(null);

  /** The tenant's ready-made notes and cancel reasons — the list has them already, from the same read. */
  readonly noteChoices = input<OrderChoicesDto>();

  /** Its actions that leave the page (Düzenle, Tamir) open in a new tab: the entry form hosts it, and keeps what is typed. */
  readonly inNewTab = input(false);

  /** Something on the order was saved — its row in the list says otherwise now. */
  readonly changed = output<void>();

  /** The customer was tapped: the host opens their drawer over this one — or, when it is open under it, comes back. */
  readonly customerOpened = output<number>();

  /**
   * "Güncelle" is about to leave the host for the order's edit page, by a plain click on the link: the host leaves a way
   * back, so that Back opens this drawer again. A new tab leaves the host as it is, and Ctrl, Shift or a middle click
   * leave the link to the browser, which opens one.
   */
  readonly editOpened = output<number>();

  protected readonly isOpen = computed(() => this.orderId() !== null);

  protected followEdit(event: MouseEvent, orderId: number): void {
    if (this.inNewTab() || event.ctrlKey || event.metaKey || event.shiftKey || event.button !== 0) {
      return;
    }
    this.editOpened.emit(orderId);
  }

  constructor() {
    // Back closes the order instead of leaving the list — the rule every modal here follows.
    injectModalHistory(this.isOpen, () => {
      this.orderId.set(null);
      return true;
    });
  }

  private readonly orderResource = rxResource({
    params: () => this.orderId() ?? undefined,
    // Suppressed: the drawer draws its own failure, with a retry.
    stream: ({ params }) => this.api.getTrackedOrder(params, suppressErrors()),
  });
  protected readonly detail = valueOr(this.orderResource, null);
  protected readonly failed = computed(() => !!this.orderResource.error());
  protected readonly loading = this.orderResource.isLoading;

  /**
   * What the conflict says: that the order is cancelled, or returned, here, and ikas's own status named ("ikas'ta ise
   * «Hazırlanıyor» görünüyor") — or, where it is not read yet, that the close there is not known to be made. A web order
   * closed here that ikas has closed neither way is the conflict (`TrackedOrder.InChannelConflict`, the server's rule);
   * the drawer only words it.
   */
  protected readonly conflictMessage = computed(() => {
    const order = this.detail()?.order;
    const returned = order?.status === 'Returned';
    const status = order?.channelStatus;
    if (!status)
      return returned
        ? this.t('orderTracking.conflict.messageReturnedUnread')
        : this.t('orderTracking.conflict.messageUnread');
    const named = { status: this.t(`orderTracking.status.${status}`) };
    return returned
      ? this.t('orderTracking.conflict.messageReturned', named)
      : this.t('orderTracking.conflict.message', named);
  });

  /**
   * What the DHL conflict says: the order is cancelled here but DHL's parcel is still tied to it, at DHL's own step — a
   * parcel to stop — or, once DHL has brought it back, only the match left to take off. Worded by the parcel, whichever
   * channel the order came by: a typed order has no ikas status to name. The server's rule is
   * `TrackedOrder.InDhlConflict`; the drawer only words it.
   */
  protected readonly dhlConflictMessage = computed(() => {
    const step = this.detail()?.order.carrierStep;
    if (!step || step === 'Returned') return this.t('orderTracking.dhlConflict.messageReturned');
    return this.t('orderTracking.dhlConflict.message', {
      step: this.t(`orderTracking.carrierStep.${step}`),
    });
  });

  /** The cancel reasons the dialog offers: the tenant's, the ones in use. */
  protected readonly cancelReasonNames = computed(() => activeNames(this.noteChoices()?.cancelReasons));

  protected readonly callOpen = signal(false);
  protected readonly dayOpen = signal(false);
  protected readonly shipmentOpen = signal(false);
  protected readonly compareOpen = signal(false);
  protected readonly movingLine = signal<number | null>(null);
  protected readonly dismissing = signal(false);
  protected readonly cancellingCallBack = signal(false);

  /**
   * "Siparişi iptal et" is open: either channel, and the dialog asks for a reason from the tenant's list — a cancelled
   * order always holds one (`TrackedOrder.CancelReason`).
   */
  protected readonly cancelOpen = signal(false);

  /** The terms or the notes are being saved — the two panels wait for each other (`termsBody`). */
  protected readonly termsSaving = signal(false);

  protected reload(): void {
    this.orderResource.reload();
  }

  /** A dialog saved: the order is read again, and the list told. */
  protected saved(): void {
    this.reload();
    this.changed.emit();
  }

  /**
   * "Aramayı sil": a call logged by mistake, asked first — its note goes with it, and the timeline keeps only that a call
   * was deleted. The server says who may (`canDelete`) and refuses anyone else.
   */
  protected deleteCall(call: TrackedOrderCallDto): void {
    const orderId = this.orderId();
    if (orderId === null) return;
    this.confirm.confirmDelete(() => this.api.deleteTrackedOrderCall(orderId, call.id), {
      header: this.t('orderTracking.call.delete'),
      message: this.t('orderTracking.call.deleteMessage'),
      successMessage: this.t('orderTracking.call.deleted'),
      acceptLabel: this.t('orderTracking.call.delete'),
      onSuccess: () => this.saved(),
    });
  }

  /**
   * "Tekrar aramayı kaldır": the tenant gives up the call-back. The order leaves "Aranacaklar"; the calls already logged
   * stay, and the timeline gets a step.
   */
  protected async cancelCallBack(): Promise<void> {
    const orderId = this.orderId();
    if (orderId === null) return;
    this.cancellingCallBack.set(true);
    try {
      await lastValueFrom(this.api.cancelTrackedOrderCallBack(orderId));
      this.toast.success(this.t('orderTracking.event.CallBackCancelled'));
      this.saved();
    } catch {
      // The interceptor said what went wrong; the order still holds its call-back.
    } finally {
      this.cancellingCallBack.set(false);
    }
  }

  /**
   * What a piece's picker holds: the stage it stands on; {@link NO_STAGE} for a piece on none; nothing for one whose stage
   * was deleted — it keeps the name as a grey tag beside the picker, which has no row that is the name.
   */
  protected pickedStage(line: TrackedOrderLineDto): number | null {
    return line.stageId ?? (line.stageName ? null : NO_STAGE);
  }

  /**
   * Moves one piece to the stage picked, or to none for {@link NO_STAGE} — saved as it is picked, read back so the timeline
   * shows it.
   *
   * <p>The picker has taken what was picked before it says so, so this is a request the server may refuse: the piece in the
   * order read is moved first, which is what the picker is bound to, and put back as it was when the server refuses. The
   * read after the save does not move the picker: it returns what the move or the revert already wrote, and a bound value
   * that has not changed is not pushed again. The revert therefore relies on the moved piece reaching the picker's binding
   * in a change-detection pass before the failure comes back; the request is always asynchronous, so in practice it does.</p>
   */
  protected async setStage(line: TrackedOrderLineDto, picked: number | null): Promise<void> {
    const orderId = this.orderId();
    if (orderId === null) return;
    const stageId = picked === NO_STAGE ? null : picked;
    this.movingLine.set(line.id);
    this.patchLine(line.id, { stageId, stageName: null, stageColor: null, stageSetAt: null });
    try {
      await lastValueFrom(this.api.setTrackedOrderLineStage(orderId, line.id, { stageId }));
      this.changed.emit();
    } catch {
      // The interceptor said what went wrong; the piece stands where it did.
      this.patchLine(line.id, line);
    } finally {
      this.movingLine.set(null);
      this.reload();
    }
  }

  /**
   * Writes into one piece of the order held. Nothing is held while the read failed, and `update` throws then, so the guard
   * is `hasValue()`.
   */
  private patchLine(lineId: number, changes: Partial<TrackedOrderLineDto>): void {
    if (!this.orderResource.hasValue()) return;
    this.orderResource.update((held) => ({
      ...held,
      order: {
        ...held.order,
        lines: held.order.lines.map((line) =>
          line.id === lineId ? { ...line, ...changes } : line,
        ),
      },
    }));
  }

  /**
   * "İadeden yeniden sevk et": asked first — a new order and a new parcel are made — then the new order opens in the
   * drawer, the list told.
   */
  protected resend(): void {
    const orderId = this.orderId();
    if (orderId === null) return;
    let made: number | null = null;
    this.confirm.confirmAction(
      () => this.api.resendTrackedOrder(orderId).pipe(tap((id) => (made = id))),
      {
        header: this.t('orderTracking.detail.resendTitle'),
        message: this.t('orderTracking.detail.resendMessage'),
        successMessage: this.t('orderTracking.detail.resent'),
        acceptLabel: this.t('orderTracking.detail.resend'),
        acceptIcon: 'pi pi-replay',
        onSuccess: () => {
          this.saved();
          if (made !== null) this.orderId.set(made);
        },
      },
    );
  }

  /**
   * "Siparişi geri aç": a cancel taken back, either channel — asked first, the words saying where the order stands after:
   * a web order where ikas says, a typed one with its customer's purchases counted again.
   */
  protected reopen(web: boolean): void {
    const orderId = this.orderId();
    if (orderId === null) return;
    this.confirm.confirmAction(() => this.api.reopenTrackedOrder(orderId), {
      header: this.t('orderTracking.detail.reopenTitle'),
      message: this.t(
        web ? 'orderTracking.detail.reopenMessage' : 'orderTracking.detail.reopenTypedMessage',
      ),
      successMessage: this.t('orderTracking.detail.reopened'),
      acceptLabel: this.t('orderTracking.detail.reopen'),
      acceptIcon: 'pi pi-replay',
      onSuccess: () => this.saved(),
    });
  }

  /**
   * "Bu mükerrer değil", or taken back — saved on the tap, like the terms; the order is read again and the list told,
   * whose icons follow.
   */
  protected async dismissDuplicate(dismissed: boolean): Promise<void> {
    const orderId = this.orderId();
    if (orderId === null) return;
    await runBusy(
      this.dismissing,
      () =>
        lastValueFrom(this.api.dismissTrackedOrderDuplicate(orderId, { id: orderId, dismissed })),
      () => this.saved(),
    );
  }

  /** "Siparişi sil": a cancelled WhatsApp order opened by mistake, gone for good — the drawer closes on it. */
  protected remove(number: number): void {
    const orderId = this.orderId();
    if (orderId === null) return;
    this.confirm.confirmDelete(() => this.api.deleteTrackedOrder(orderId), {
      header: this.t('orderTracking.detail.delete'),
      message: this.t('orderTracking.detail.deleteMessage', { number }),
      successMessage: this.t('orderTracking.detail.deleted'),
      acceptLabel: this.t('orderTracking.detail.delete'),
      onSuccess: () => {
        this.orderId.set(null);
        this.changed.emit();
      },
    });
  }

  /** A timeline step in words: what happened, and what it was about. */
  protected eventLabel(event: TrackedOrderEventDto): string {
    const what = this.t(`orderTracking.event.${event.kind}`);
    if (!event.detail) return what;
    // The day the call-back was set for travels as yyyy-MM-dd, and after a space the note written beside it; the label
    // words the day, and the note follows it as written.
    if (event.kind === 'CallBackSet') {
      const day = this.t('orderTracking.event.CallBackSet', {
        date: event.detail.slice(0, 10).split('-').reverse().join('.'),
      });
      const note = event.detail.slice(11);
      return note ? `${day}: ${note}` : day;
    }
    // A parcel's step carries the status it moved to, a web-shop step or an edit what it was about — names the server
    // writes, worded here.
    // DHL's step travels as `{step}|{DHL's own sentence}`: the step is worded first — it is always there — and the
    // sentence is what DHL said, shown as it came after it.
    if (event.kind === 'DhlParcelTaken') {
      const [step, ...rest] = event.detail.split('|');
      const sentence = rest.join('|');
      const named = (CARRIER_STEPS as readonly string[]).includes(step)
        ? this.t(`orderTracking.carrierStep.${step}`)
        : '';
      const said = carrierSaid(named, sentence);
      return said ? `${what}: ${said}` : what;
    }
    if (event.kind === 'ShipmentUpdated')
      return `${what}: ${this.t(`orderTracking.status.${event.detail}`)}`;
    if (event.kind === 'ChannelUpdated' || event.kind === 'Edited') {
      const parts = event.detail
        .split(',')
        .map((part) => this.t(`orderTracking.event.part.${part}`));
      return `${what}: ${parts.join(', ')}`;
    }
    return `${what}: ${event.detail}`;
  }

  /** A piece's attributes that are set, each named. */
  protected attributes(line: TrackedOrderLineDto): { label: string; value: string }[] {
    return lineAttributes(this.t, line);
  }

  /** The address as the carrier's form wants it, for a paste into the DHL page. */
  protected async copyAddress(): Promise<void> {
    const d = this.detail();
    if (!d) return;
    const o = d.order;
    try {
      await navigator.clipboard.writeText(
        `${o.customerName}\n${o.phone}\n${d.addressLine}\n${o.district} / ${o.city}`,
      );
      this.toast.info(this.t('orderTracking.detail.copied'));
    } catch {
      // No clipboard in this browser; the address is on the screen to copy by hand.
    }
  }
}
