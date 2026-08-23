import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { SalesService } from '@core/api/sales/sales.service';
import type { SaleItemDto, SaleTenderDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { SessionStore } from '@core/state';
import { PageHeader } from '@shared/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';

/**
 * One fiş, both baskets, and the one thing that may still happen to it.
 *
 * <p>The two baskets stay apart at every width. Merging them into one list of "movements" would lose
 * the only distinction the document exists to record — what left and what arrived — and the residual
 * under them would stop being derivable by eye.</p>
 */
@Component({
  selector: 'app-sale-detail',
  imports: [DatePipe, DecimalPipe, RouterLink, ButtonDirective, Message, Skeleton, Tag, PageHeader],
  templateUrl: './sale-detail.html',
})
export class SaleDetail {
  private readonly api = inject(SalesService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly session = inject(SessionStore);
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  /** From the route. `numberAttribute` because a route param arrives as a string. */
  readonly id = input.required({ transform: numberAttribute });

  private readonly resource = rxResource({
    params: () => ({ id: this.id() }),
    stream: ({ params }) => this.api.getSaleById(params.id),
  });

  protected readonly sale = computed(() => this.resource.value() ?? null);
  protected readonly isLoading = computed(() => this.resource.isLoading());
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /**
   * Cancelling reverses drawer movements and a customer's debt, so it is a supervisor's call — the
   * same line the endpoint's policy draws. Hiding the button is an honest UI, never the boundary.
   */
  protected readonly canCancel = computed(
    () => this.session.canManageStore() && this.sale()?.status === 'Completed',
  );

  /** A product line has no valuable; the snapshot columns name it instead. */
  protected itemLabel(item: SaleItemDto): string {
    if (item.asset) return this.namer.label(item.asset);

    return item.productName
      ? `${item.productCode} · ${item.productName}`
      : (item.productCode ?? '');
  }

  protected tenderLabel(tender: SaleTenderDto): string {
    return this.namer.label(tender.asset);
  }

  /**
   * Reverses the fiş, behind a confirmation.
   *
   * Through `ConfirmDialogHelper`, which owns the dialog, the in-flight lock and the success toast —
   * so a refusal (a drawer that has already spent what the fiş put into it) surfaces through the
   * interceptor exactly as everywhere else, and this method holds no state of its own.
   */
  protected cancel(): void {
    const sale = this.sale();
    if (!sale) return;

    this.confirm.confirmAction(() => this.api.cancelSale(sale.id, { id: sale.id, reason: null }), {
      header: this.t('sale.cancelTitle'),
      message: this.t('sale.cancelConfirm', { documentNo: sale.documentNo }),
      successMessage: this.t('sale.cancelled'),
      severity: 'error',
      acceptLabel: this.t('sale.cancelAccept'),
      acceptSeverity: 'danger',
      acceptIcon: 'pi pi-times-circle',
      onSuccess: () => this.resource.reload(),
    });
  }
}
