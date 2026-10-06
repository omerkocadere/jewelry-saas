import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import type { ProfitRankRowDto, ProfitReportDto, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { Explain, LoadError } from '@shared/ui';
import { Card } from 'primeng/card';
import { SelectButton } from 'primeng/selectbutton';
import { ProfitLine, ProfitLines } from '../profit-lines/profit-lines';
import { earningTotals, rankByUnit, unitName } from './earning-units';

/**
 * ⭐ What the counter earned over the period — işlem kârı, one line per unit — the half a seller
 * never sees.
 *
 * <p><b>Per unit, never added.</b> Gold fişler earn has altın, silver ones has gümüş, and a watch
 * earns money in the currency it was bought in. The report sends one row per unit and this draws a
 * line for each — Altın kârı, Gümüş kârı, € kârı. A total across units would be a number with no
 * unit.</p>
 *
 * <p><b>A fiş whose profit could not be worked out is a note, not a figure.</b> It appears under the
 * totals only on a period that has one.</p>
 *
 * <p><b>The rankings are per unit too.</b> Sellers and stores are ordered by what they earned in the
 * unit picked above them; a period that earned in one unit asks nothing.</p>
 *
 * <p><b>Admin only, and this component never enters the DOM for anyone else.</b> The host does not
 * even fetch. Hiding it is an honest UI and never the boundary — the endpoint's policy is.</p>
 *
 * <p><b>What is not here</b>, deliberately: a ranking of products (a piece earns nothing on its own —
 * the fiş it went out on does), and the old splits by drawer, tender, target and milyem, which
 * measured a model the shop no longer keeps.</p>
 */
@Component({
  selector: 'app-earnings-panel',
  // The page's own twelve columns: the two sections take the left seven, as the sales lists above
  // them do, so a card of three columns is not stretched across a wide screen. A component boundary
  // drops the screen's `flex flex-col gap-4` — an unstyled host is `display: inline` — so the rhythm
  // is restated here.
  host: { class: 'grid grid-cols-1 gap-4 xl:grid-cols-12' },
  imports: [Card, Explain, LoadError, ProfitLines, SelectButton, SIGNAL_FORM],
  templateUrl: './earnings-panel.html',
})
export class EarningsPanel {
  protected readonly t = injectT();

  readonly report = input.required<ProfitReportDto | null>();

  /** Store names for the ranking, which travels as ids so a renamed branch still reads correctly. */
  readonly stores = input.required<Map<number, string>>();

  readonly failed = input(false);

  /** The host owns the request, so it owns the retry. */
  readonly retry = output<void>();

  protected readonly totals = computed(() => this.report()?.totals ?? null);

  /** One line per unit the period earned in, its unit named once — for the line and the toggle. */
  private readonly totalUnits = computed(() =>
    earningTotals(this.totals()?.profits ?? []).map((total) => ({
      ...total,
      name: unitName(total.unit, this.t),
    })),
  );

  protected readonly totalLines = computed<ProfitLine[]>(() =>
    this.totalUnits().map(({ unit, name, amount, documentCount }) => ({
      key: unit,
      label: this.t('reports.profit.unitProfit', { unit: name }),
      unit,
      amount,
      documentCount,
    })),
  );

  /**
   * The unit the rankings are ordered by.
   *
   * <p>Kept across reloads while the period still earned in it — a jeweler comparing sellers in gold
   * does not want to be thrown back to the first unit when the date changes — and moved to the first
   * unit when it did not.</p>
   */
  private readonly ranking = linkedSignal<
    readonly SettlementUnit[],
    { unit: SettlementUnit | null }
  >({
    source: () => this.totalUnits().map((total) => total.unit),
    computation: (units, previous) => {
      const kept = previous?.value.unit;

      return { unit: kept != null && units.includes(kept) ? kept : (units[0] ?? null) };
    },
  });

  /** A toggle, not a filter: no validators, no submit — the model is the choice. */
  protected readonly rankingForm = form(this.ranking);

  protected readonly rankingUnit = computed(() => this.ranking().unit);

  protected readonly unitOptions = computed(() =>
    this.totalUnits().map((total) => ({ value: total.unit, label: total.name })),
  );

  protected readonly sellerLines = computed(() =>
    this.rankedLines(this.report()?.bySeller ?? [], null),
  );
  protected readonly storeLines = computed(() =>
    this.rankedLines(this.report()?.byStore ?? [], this.stores()),
  );

  /**
   * A ranking's rows as lines, by what each earned in the ranked unit.
   *
   * <p>`names` resolves the labels the server left blank — stores, whose names the client already
   * holds. Resolved here rather than joined server-side so a renamed branch reads correctly on an old
   * report: the figures are history, the name is current, and only one of those should be frozen.</p>
   */
  private rankedLines(
    rows: readonly ProfitRankRowDto[],
    names: ReadonlyMap<number, string> | null,
  ): ProfitLine[] {
    const unit = this.rankingUnit();

    if (unit === null) return [];

    return rankByUnit(rows, unit).map(({ row, amount, documentCount }) => ({
      key: `${row.id ?? 'none'}-${row.label}`,
      label:
        row.label ||
        (row.id === null ? null : names?.get(row.id)) ||
        this.t('reports.profit.unnamed'),
      unit,
      amount,
      documentCount,
    }));
  }
}
