import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, input, model } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type { TrackedOrderDetailDto, TrackedOrderLineDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { PhonePipe } from '@shared/phone';
import { AppDialog, ImagePreview, LoadError } from '@shared/ui';
import { forkJoin } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { lineAttributes, statusSeverity } from '../order-labels';
import { COMPARE_ROWS, differences, type CompareRow } from './order-compare';

/** Each row's label: the drawer's own words where it has them. */
const ROW_LABELS: Record<CompareRow, string> = {
  orderedAt: 'orderTracking.field.orderedAt',
  status: 'orderTracking.compare.status',
  customer: 'orderTracking.field.customer',
  phone: 'orderTracking.field.phone',
  address: 'orderTracking.compare.address',
  products: 'orderTracking.entry.pieces',
  total: 'orderTracking.field.amount',
  payment: 'orderTracking.field.payment',
  notes: 'orderTracking.detail.notes',
  giftNote: 'orderTracking.field.giftNote',
  customerNote: 'orderTracking.field.customerNote',
  shipping: 'orderTracking.compare.shipping',
};

/**
 * "Mükerrer siparişleri karşılaştır": the order on screen and every order it may duplicate, side by side — a column
 * each, the order on screen first, the same facts on every row — so the tenant sees whether it is one purchase taken
 * twice without opening them one after another.
 *
 * <p><b>What differs is marked</b> ({@link differences}): a cell that is not what the order on screen says is in the
 * warning colour with an icon named "Farklı", never the colour alone.</p>
 *
 * <p><b>A phone scrolls the columns sideways inside the dialog</b>, the labels held on the left (`p-table`'s frozen
 * column), each order a readable width; a desk shows two or three without scrolling.</p>
 *
 * <p>The order on screen is the drawer's, already read; the others are read here, one request each, side by side,
 * while the dialog is open. "Siparişi aç" is a link to a new tab — the list there opens the order in its drawer
 * (`?order=`) — so the comparison stays open here; "Bu mükerrer değil" stays on the drawer's row, the one place for
 * it.</p>
 */
@Component({
  selector: 'app-order-compare-dialog',
  imports: [
    AppDialog,
    ButtonDirective,
    CurrencyPipe,
    DatePipe,
    ImagePreview,
    LoadError,
    PhonePipe,
    RouterLink,
    Skeleton,
    TableModule,
    Tag,
  ],
  templateUrl: './order-compare-dialog.html',
})
export class OrderCompareDialog {
  private readonly api = inject(OrderTrackingService);
  protected readonly t = injectT();
  protected readonly statusSeverity = statusSeverity;

  readonly visible = model.required<boolean>();
  /** The order on screen, as the drawer read it — the one the others are compared with. */
  readonly current = input.required<TrackedOrderDetailDto>();

  private readonly othersResource = rxResource({
    params: () => {
      const ids = this.current().order.duplicates.map((other) => other.id);
      return this.visible() && ids.length ? ids : undefined;
    },
    // Suppressed: the dialog draws its own failure, with a retry.
    stream: ({ params }) =>
      forkJoin(params.map((id) => this.api.getTrackedOrder(id, suppressErrors()))),
  });
  private readonly others = valueOr(this.othersResource, null);
  protected readonly failed = computed(() => !!this.othersResource.error());

  /** The order on screen, then every other one; null while the others are on their way. */
  protected readonly orders = computed(() => {
    const others = this.others();
    return others ? [this.current(), ...others] : null;
  });

  /** One row per fact: its label, and per order whether it differs from the order on screen. */
  protected readonly rows = computed(() => {
    const orders = this.orders();
    if (!orders) return [];
    const marks = differences(orders);
    return COMPARE_ROWS.map((key) => ({ key, label: this.t(ROW_LABELS[key]), marks: marks[key] }));
  });

  protected readonly attributes = (line: TrackedOrderLineDto) => lineAttributes(this.t, line);

  protected retry(): void {
    this.othersResource.reload();
  }
}
