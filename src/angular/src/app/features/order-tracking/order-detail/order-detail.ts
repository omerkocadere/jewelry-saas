import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import type { TrackedOrderEventDto, TrackedOrderLineDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { PhonePipe } from '@shared/phone';
import { LoadError, PageHeader, UserName } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Select } from 'primeng/select';
import { Tag } from 'primeng/tag';
import { TimelineModule } from 'primeng/timeline';
import { statusSeverity } from '../order-labels';
import { OrderCallDialog, OrderShipmentDialog, OrderTermsDialog } from './order-dialogs';

/**
 * One order in full: who and where, every piece with its picture and what to write on it, the production
 * stage of each, the calls to the customer, and the order's timeline — who did what, when.
 *
 * <p><b>A piece's stage is set where it is read</b>: the list beside each piece saves as it is picked, the
 * way a sheet's cell is filled in. "Sevke hazır" on one piece and "P18" on the other is the case it is for.</p>
 *
 * <p><b>What the shop may change follows who owns the order</b> (`TrackedOrder`): an order typed here is
 * edited whole and cancelled here; a web order's customer, pieces and parcel are the web shop's, and only
 * the shop's own decisions — the kind, the ship-after date, urgency, its notes — are edited here.</p>
 */
@Component({
  selector: 'app-order-detail',
  imports: [
    ButtonDirective,
    Card,
    CurrencyPipe,
    DatePipe,
    FormsModule,
    LoadError,
    OrderCallDialog,
    OrderShipmentDialog,
    OrderTermsDialog,
    PageHeader,
    PhonePipe,
    RouterLink,
    Select,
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
  protected readonly t = injectT();
  protected readonly statusSeverity = statusSeverity;

  protected readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));

  private readonly orderResource = rxResource({
    params: () => (Number.isInteger(this.id) && this.id > 0 ? this.id : undefined),
    // Suppressed: the page draws its own failure, with a retry.
    stream: ({ params }) => this.api.getTrackedOrder(params, suppressErrors()),
  });
  protected readonly detail = valueOr(this.orderResource, null);
  protected readonly failed = computed(() => !!this.orderResource.error());
  protected readonly loading = this.orderResource.isLoading;

  private readonly setupResource = rxResource({ stream: () => this.api.getOrderTrackingSetup() });
  private readonly setup = valueOr(this.setupResource, null);

  /** The stages a piece can be moved to: the active ones, and the one it stands on if retired since. */
  protected readonly stageOptions = computed(() =>
    (this.setup()?.stages ?? []).filter((stage) => stage.isActive),
  );

  protected readonly termsOpen = signal(false);
  protected readonly callOpen = signal(false);
  protected readonly shipmentOpen = signal(false);
  protected readonly movingLine = signal<number | null>(null);

  protected reload(): void {
    this.orderResource.reload();
  }

  /** Moves one piece to a stage — saved as it is picked, read back so the timeline shows it. */
  protected async setStage(line: TrackedOrderLineDto, stageId: number | null): Promise<void> {
    this.movingLine.set(line.id);
    try {
      await lastValueFrom(this.api.setTrackedOrderLineStage(this.id, line.id, { stageId }));
      this.reload();
    } catch {
      // The interceptor said what went wrong; the read below puts the list back as it was.
      this.reload();
    } finally {
      this.movingLine.set(null);
    }
  }

  protected cancel(): void {
    this.confirm.confirmAction(() => this.api.cancelTrackedOrder(this.id), {
      header: this.t('orderTracking.detail.cancelTitle'),
      message: this.t('orderTracking.detail.cancelMessage'),
      successMessage: this.t('orderTracking.detail.cancelled'),
      severity: 'error',
      acceptLabel: this.t('orderTracking.detail.cancel'),
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
      onSuccess: () => this.reload(),
    });
  }

  /** A timeline step in words: what happened, and what it was about. */
  protected eventLabel(event: TrackedOrderEventDto): string {
    const what = this.t(`orderTracking.event.${event.kind}`);
    if (!event.detail) return what;
    // A parcel's step carries the status it moved to — a name the server writes, worded here.
    return event.kind === 'ShipmentUpdated'
      ? `${what}: ${this.t(`orderTracking.status.${event.detail}`)}`
      : `${what}: ${event.detail}`;
  }

  protected attributes(line: TrackedOrderLineDto): { label: string; value: string }[] {
    return (
      [
        ['Figure', line.figure],
        ['Size', line.size],
        ['ChainType', line.chainType],
        ['Plating', line.plating],
        ['StoneStyle', line.stoneStyle],
        ['DesignTemplate', line.designTemplate],
      ] as const
    )
      .filter(([, value]) => !!value)
      .map(([field, value]) => ({
        label: this.t(`orderTracking.lineField.${field}`),
        value: value!,
      }))
      .concat(line.extraOptions.map((option) => ({ label: option.name, value: option.value })));
  }

  protected copied(): void {
    this.toast.info(this.t('orderTracking.detail.copied'));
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
      this.copied();
    } catch {
      // No clipboard in this browser; the address is on the screen to copy by hand.
    }
  }
}
