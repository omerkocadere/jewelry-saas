import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { GetProfitReportParams, GetSummaryParams, SalesSummaryDto } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { Explain, GuideDrawer, LoadError, PageHeader, StatCard, type StatAccent } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { rangeOf, type ProfitPeriod } from './profit-period';
import { ProfitRankList } from './profit-rank-list/profit-rank-list';

/**
 * ⭐ "Bugün ne aldık, ne verdik, ne kazandık" — closing time, on one screen.
 *
 * <p><b>One screen because it is one question asked twice.</b> The takings and the earnings were two
 * routes over the same documents with the same date filter, and the earnings one shipped with no way
 * to reach it at all. A jeweler cashing up looked at what the drawer took and had no idea whether the
 * day had been worth having — the figure that answers that was one route away and nobody knew.</p>
 *
 * <p><b>Two requests, not one.</b> The takings are every role's and are never cached; the earnings
 * are TenantAdmin's and are. Folding them into one endpoint would impose the stricter of each on
 * both. The earnings resource simply does not fetch for a seller — `params` returns
 * <c>undefined</c>, which is the only honest way to say "nothing to ask yet".</p>
 *
 * <p>375 px first: the period presets on their own row, then the drawer, then the dates when the
 * period is custom. Figures are two columns on a phone and four from `xl` — four short numbers
 * stacked would put the gold position below the fold on the one screen read while cashing up.</p>
 */
@Component({
  selector: 'app-day-summary',
  imports: [
    DatePicker,
    DatePipe,
    Explain,
    FineGramPipe,
    FloatLabel,
    GuideDrawer,
    LoadError,
    Message,
    PageHeader,
    ProfitRankList,
    Select,
    SelectButton,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
    StatCard,
  ],
  templateUrl: './day-summary.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DaySummary {
  private readonly sales = inject(SalesService);
  private readonly reports = inject(ReportsService);
  private readonly vaults = inject(VaultsService);
  private readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  /**
   * A signed result, coloured by its direction — red down, green up, nothing at zero.
   *
   * <p><b>Two tiles use it and no others.</b> The total is what the day came to and the variance is
   * how that compared to the labels; a jeweler cashing up reads those two and nothing else. Their
   * components — item profit, buying gain, takings — stay <c>neutral</c>, so the screen has an
   * answer and a supporting cast rather than eight tiles shouting at once. That is also why zero is
   * not a success: a day with no sales would otherwise close in green, and a screen where every
   * tile is coloured is a screen where colour has stopped meaning anything. See
   * <c>stat-accent.ts</c>.</p>
   */
  protected signTone(value: number): StatAccent {
    if (value < 0) return 'error';
    return value > 0 ? 'success' : 'neutral';
  }

  /**
   * Whether the earnings half is drawn at all.
   *
   * <p>Mirrors the endpoint's own policy exactly. Hiding it is an honest UI and never the boundary —
   * the server refuses a seller regardless, which is why the resource below does not even ask.</p>
   */
  protected readonly isAdmin = inject(SessionStore).isTenantAdmin;

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      period: 'today' as ProfitPeriod,
      vaultId: null as number | null,
      from: new Date(),
      to: new Date(),
    };
  }

  private readonly criteria = signal(DaySummary.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly periods = computed(() =>
    (['today', 'week', 'month', 'custom'] as const).map((value) => ({
      value,
      label: this.t(`reports.profit.period.${value}`),
    })),
  );

  /**
   * The window the presets resolve to.
   *
   * <p>One signal drives both requests: the picker writes `period`, the datepickers write
   * `from`/`to`, and both land in the same model rather than a preset and a range free to disagree
   * about which one the query should believe.</p>
   */
  protected readonly range = computed(() => {
    const criteria = this.criteria();

    return rangeOf(criteria.period, new Date(), { from: criteria.from, to: criteria.to });
  });

  protected readonly isCustom = computed(() => this.criteria().period === 'custom');

  private readonly vaultResource = rxResource({
    params: () => ({}),
    stream: () => this.vaults.getVaultOptions(),
  });

  /**
   * Every drawer the caller can name, not only the ones assigned to them: a supervisor asking what
   * the front counter took is asking about a drawer they do not sell from. Both handlers apply the
   * same reachability rule to the figures, so an unreachable pick returns nothing rather than
   * someone else's takings.
   */
  private readonly vaultsOrEmpty = valueOr(this.vaultResource, []);

  protected readonly vaultOptions = computed(() =>
    this.vaultsOrEmpty().map((vault) => ({ value: vault.id, label: vault.name })),
  );

  /** Store names for the ranking, which travels as ids so a renamed branch still reads correctly. */
  protected readonly stores = computed(
    () => new Map(this.lookup.stores().map((store) => [store.id, store.name])),
  );

  // ── What the drawer took ─────────────────────────────────────────────

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice. The vault options fetch above is NOT suppressed — it has no inline error
  // state, so the toast is its only report.
  private readonly takingsResource = rxResource({
    params: () => ({ ...this.range(), vaultId: this.criteria().vaultId }),
    stream: ({ params }) =>
      this.sales.getSummary(
        {
          VaultId: params.vaultId ?? undefined,
          From: formatDay(params.from),
          To: formatDay(params.to),
        } satisfies GetSummaryParams,
        suppressErrors(),
      ),
  });

  protected readonly takings = valueOr(this.takingsResource, null);
  protected readonly takingsLoading = this.takingsResource.isLoading;
  protected readonly takingsError = computed(() => this.takingsResource.status() === 'error');

  protected readonly tenders = computed(() => this.takings()?.byTender ?? []);

  /**
   * The commission the shop bore, as one figure — the server's answer, not a fold over the rows
   * here, so the headline and the breakdown below it cannot drift apart.
   */
  protected readonly commissionBorne = computed(() => this.takings()?.commissionBorne ?? 0);

  /**
   * The currency these figures are read in — the server's own answer, never re-derived.
   *
   * <p>The summary sums only documents in the tenant's preferred currency and names that currency on
   * the DTO, so the label and the figures cannot disagree. The lookup fallback covers only the moment
   * before the first answer arrives.</p>
   */
  protected readonly currency = computed(
    () => this.takings()?.currency ?? this.lookup.preferredCurrency(),
  );

  protected pureGoldNet(summary: SalesSummaryDto): number {
    return summary.pureGoldIn - summary.pureGoldOut;
  }

  // ── What the day earned ──────────────────────────────────────────────

  // `undefined` from `params` is the only way to say "do not fetch": `null` is a valid param value
  // and the request would go out, and faking it inside `stream` reports resolved for data never
  // fetched.
  private readonly profitResource = rxResource({
    params: () =>
      this.isAdmin() ? { ...this.range(), vaultId: this.criteria().vaultId } : undefined,
    stream: ({ params }) =>
      this.reports.getProfitReport(
        {
          From: formatDay(params.from),
          To: formatDay(params.to),
          VaultId: params.vaultId ?? undefined,
        } satisfies GetProfitReportParams,
        suppressErrors(),
      ),
  });

  protected readonly profit = valueOr(this.profitResource, null);
  protected readonly profitError = computed(() => this.profitResource.status() === 'error');

  protected readonly totals = computed(() => this.profit()?.totals ?? null);
  protected readonly byProduct = computed(() => this.profit()?.byProduct ?? []);
  protected readonly bySeller = computed(() => this.profit()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.profit()?.byStore ?? []);

  /**
   * The best day of the period, so the daily series says something without a chart.
   *
   * <p>A chart was the obvious answer and is the wrong one: a shop owner asking "kaç has kazandık"
   * wants the total and the one day that stands out, and a sparkline of eleven bars at 375 px is
   * decoration.</p>
   */
  protected readonly bestDay = computed(() => {
    const days = this.profit()?.daily ?? [];
    if (days.length === 0) return null;

    return days.reduce((best, day) => (day.totalProfit > best.totalProfit ? day : best));
  });

  /** Days with any activity — the denominator the reader assumes when they see a best day. */
  protected readonly dayCount = computed(() => this.profit()?.daily.length ?? 0);

  protected reload(): void {
    this.takingsResource.reload();
    this.profitResource.reload();
  }
}
