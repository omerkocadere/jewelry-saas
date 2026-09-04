import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { GetProfitReportParams, GetSummaryParams } from '@core/api/models';
import { ReportsService } from '@core/api/reports/reports.service';
import { SalesService } from '@core/api/sales/sales.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { EarningsPanel } from './earnings-panel/earnings-panel';
import { GoodsFlow } from './goods-flow/goods-flow';
import { MoneyFlow } from './money-flow/money-flow';
import { rangeOf, type DatePreset } from '../shared/date-presets';

/**
 * ⭐ "Bugün ne aldık, ne verdik, ne kazandık" — closing time, on one screen.
 *
 * <p><b>Money, then goods, then earnings — never "satış" and "tahsilat".</b> The screen used to
 * report the two sides of a fiş, and a purchase fills those the other way round from a sale: a day
 * of one ring sold for ₺42.000 and one hurda bought for ₺60.000 read as ₺102.000 of sales against
 * ₺102.000 of takings, each total mixing a sale with a purchase and lira with metal. The shop owner
 * who saw it said he understood none of it, and he was right — neither figure had happened. Lira and
 * grams are separated first, direction second, and each total carries its own breakdown directly
 * beneath it rather than one list floating under a pair of headline numbers.</p>
 *
 * <p><b>One drawer filter drives everything.</b> Picking a kasa narrows the money, the goods and the
 * earnings together — "bu kasanın günü" is one question, and a filter that reached only half the
 * screen would answer it with two periods at once.</p>
 *
 * <p><b>Two requests, not one.</b> The money and goods are every role's and are never cached; the
 * earnings are TenantAdmin's and are. Folding them into one endpoint would impose the stricter of
 * each on both. The earnings resource simply does not fetch for a seller — `params` returns
 * <c>undefined</c>, which is the only honest way to say "nothing to ask yet".</p>
 *
 * <p>375 px first: the period presets on their own row, then the drawer, then the dates when the
 * period is custom. Every panel below is a single column of label-left, figure-right rows — nothing
 * scrolls sideways and nothing needs a second column to make sense.</p>
 */
@Component({
  selector: 'app-day-summary',
  imports: [
    DatePicker,
    EarningsPanel,
    EmptyState,
    FloatLabel,
    GoodsFlow,
    GuideDrawer,
    LoadError,
    MoneyFlow,
    PageHeader,
    Select,
    SelectButton,
    SIGNAL_FORM,
    Skeleton,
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
   * Whether the earnings half is drawn at all.
   *
   * <p>Mirrors the endpoint's own policy exactly. Hiding it is an honest UI and never the boundary —
   * the server refuses a seller regardless, which is why the resource below does not even ask.</p>
   *
   * <p><b><code>canSeeEarnings</code>, not <code>isTenantAdmin</code>.</b> The profit endpoint runs
   * under <c>TenantAdminOrSuperAdmin</c>, so asking the narrower question left a SuperAdmin — and
   * anyone impersonating a shop — looking at a day summary with the earnings panel missing and no
   * request ever sent for it. This is the signal that exists to name that policy on the client.</p>
   */
  protected readonly isAdmin = inject(SessionStore).canSeeEarnings;

  /**
   * The guide's topics, in reading order.
   *
   * <p>The last two explain the earnings panel and the gain this screen deliberately does not show —
   * both meaningless to a reader who never sees that panel, so the array is built here rather than
   * `@if`-ed inside the drawer. Same rule, one place.</p>
   */
  protected readonly guideSections = computed(() =>
    this.isAdmin()
      ? ['split', 'money', 'goods', 'vault', 'earnings', 'notHere']
      : ['split', 'money', 'goods', 'vault'],
  );

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one visit's dates alias the next one's.
  private static defaults() {
    return {
      period: 'today' as DatePreset,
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
      label: this.t(`datePreset.${value}`),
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

  // ── What crossed the counter ─────────────────────────────────────────

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice. The vault options fetch above is NOT suppressed — it has no inline error
  // state, so the toast is its only report.
  private readonly flowResource = rxResource({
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

  protected readonly flow = valueOr(this.flowResource, null);
  protected readonly flowLoading = this.flowResource.isLoading;
  protected readonly flowError = computed(() => this.flowResource.status() === 'error');

  /**
   * Whether the period holds no fiş at all.
   *
   * <p>Answered once, here, rather than by two panels each discovering they have nothing: an empty
   * period is one fact and deserves one sentence, not a pair of blank cards.</p>
   */
  protected readonly isEmptyPeriod = computed(() => {
    const flow = this.flow();

    return flow !== null && flow.documentCount === 0 && flow.otherCurrencyDocumentCount === 0;
  });

  // ── What the period earned ───────────────────────────────────────────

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

  protected reload(): void {
    this.flowResource.reload();
    this.profitResource.reload();
  }
}
