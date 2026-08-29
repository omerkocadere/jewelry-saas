import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { GetSummaryParams, SalesSummaryDto } from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { SettlementPipe } from '@shared/money';
import { LoadError, PageHeader, StatCard } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';

/**
 * What a drawer took in, and how — the jeweler's own question:
 * <i>"A numaralı deponun toplamında şu kadar nakit oluştu, şu kadar banka havalesi oluşmuş."</i>
 *
 * <p>Opens on today and on every drawer the seller can reach, because that is the question asked at
 * closing time. Widening it is two taps; narrowing from a month would be the common case done the
 * long way round.</p>
 *
 * <p>The tender split is the reason this screen exists rather than a row on the fiş list: card and
 * transfer money never reaches a `VaultMovement` — it is at the bank, not in the çekmece — so the
 * drawer screen cannot show it and this is the only place those totals exist.</p>
 */
@Component({
  selector: 'app-sales-summary',
  imports: [
    DatePicker,
    FloatLabel,
    LoadError,
    PageHeader,
    Select,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
    StatCard,
  ],
  templateUrl: './sales-summary.html',
})
export class SalesSummary {
  private readonly api = inject(SalesService);
  private readonly vaults = inject(VaultsService);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` would hand its result straight to the model, and a shared
  // object would let one visit's dates alias the next one's.
  private static today() {
    return { vaultId: null as number | null, from: new Date(), to: new Date() };
  }

  private readonly criteria = signal(SalesSummary.today());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  private readonly vaultResource = rxResource({
    params: () => ({}),
    stream: () => this.vaults.getVaultOptions(),
  });

  /**
   * Every drawer the caller can name, not only the ones assigned to them: a supervisor asking what
   * the front counter took is asking about a drawer they do not sell from. The handler applies the
   * same reachability rule to the figures, so an unreachable pick returns nothing rather than
   * someone else's takings.
   */
  protected readonly vaultOptions = computed(() =>
    valueOr(this.vaultResource, [])().map((v) => ({ value: v.id, label: v.name })),
  );

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice. The options fetch above is NOT suppressed — it has no inline error state,
  // so the toast is its only report.
  private readonly resource = rxResource({
    params: () => this.criteria(),
    stream: ({ params }) =>
      this.api.getSummary(
        {
          VaultId: params.vaultId ?? undefined,
          From: formatDay(params.from),
          To: formatDay(params.to),
        } satisfies GetSummaryParams,
        suppressErrors(),
      ),
  });

  protected readonly summary = valueOr(this.resource, null);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  /**
   * The tenders, biggest first.
   *
   * <p>Sorted by amount rather than left in the enum's order: at closing time the question is which
   * instrument carried the day, and reading that off a fixed order means scanning every row.</p>
   */
  protected readonly tenders = computed(() =>
    [...(this.summary()?.byTender ?? [])].sort((a, b) => b.amount - a.amount),
  );

  /**
   * The commission the shop bore, as one figure.
   *
   * <p><b>The server's answer, not a subtraction over the rows.</b> It used to be `amount − net`,
   * which worked only while a store-borne card settled the fiş at its full charge. A line now settles
   * at what the shop received whoever bore the fee, so that difference is zero on every row and the
   * figure quietly vanished — the bearer is the only thing that still distinguishes the two cases,
   * and it is not on these totals.</p>
   *
   * <p>Zero on a day with no such tender, and the row is then not drawn: a permanent "0,00 komisyon"
   * teaches the reader to stop looking at it.</p>
   */
  protected readonly commissionBorne = computed(() => this.summary()?.commissionBorne ?? 0);

  /**
   * The currency these figures are read in — the server's own answer, never re-derived here.
   *
   * <p>The summary filters to documents in the tenant's preferred currency and names that currency
   * on the DTO, so the label and the figures cannot disagree: a shop that changed its preferred
   * currency mid-period sees only the current currency's documents summed here, while the fiş list
   * still shows every document in its own money. The lookup fallback covers only the moment before
   * the first answer arrives.</p>
   */
  protected readonly currency = computed(
    () => this.summary()?.currency ?? this.lookup.preferredCurrency(),
  );

  protected pureGoldNet(summary: SalesSummaryDto): number {
    return summary.pureGoldIn - summary.pureGoldOut;
  }
}
