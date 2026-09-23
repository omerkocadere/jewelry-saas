import { Component, computed, input, linkedSignal, output } from '@angular/core';
import { form } from '@angular/forms/signals';
import type { ProfitReportDto, SettlementUnit } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM } from '@shared/forms';
import { EarningPipe } from '@shared/money';
import { CardGrid, Explain, LoadError, StatCard } from '@shared/ui';
import { SelectButton } from 'primeng/selectbutton';
import { ProfitRankList } from '../profit-rank-list/profit-rank-list';
import { earningTiles, unitName } from './earning-units';

/**
 * ⭐ What the counter earned over the period — işlem kârı, one tile per unit — the half a seller
 * never sees.
 *
 * <p><b>Per unit, never added.</b> Gold fişler earn has altın, silver ones has gümüş, and a watch
 * earns money in the currency it was bought in. The report sends one row per unit and this draws a
 * tile for each — Altın kârı, Gümüş kârı, € kârı — beside the count of fişler whose profit could not
 * be worked out. A total across units would be a number with no unit.</p>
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
  // The rhythm the sections had before they were lifted out of the page. Every block below used to
  // be a direct child of the screen's own `flex flex-col gap-4`, and a component boundary drops
  // that: an unstyled host is `display: inline`, so the heading, the tiles and the panels below
  // them ended up stacked with nothing between them.
  host: { class: 'flex flex-col gap-4' },
  imports: [
    CardGrid,
    EarningPipe,
    Explain,
    LoadError,
    ProfitRankList,
    SelectButton,
    SIGNAL_FORM,
    StatCard,
  ],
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

  /**
   * One tile per unit the period earned in, each with its unit named and its title already in words —
   * the name once, for the tile and for the ranking toggle's option alike.
   */
  protected readonly tiles = computed(() =>
    earningTiles(this.totals()?.profits ?? []).map((tile) => {
      const name = unitName(tile.unit, this.t);

      return { ...tile, name, title: this.t('reports.profit.unitProfit', { unit: name }) };
    }),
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
    source: () => this.tiles().map((tile) => tile.unit),
    computation: (units, previous) => {
      const kept = previous?.value.unit;

      return { unit: kept != null && units.includes(kept) ? kept : (units[0] ?? null) };
    },
  });

  /** A toggle, not a filter: no validators, no submit — the model is the choice. */
  protected readonly rankingForm = form(this.ranking);

  protected readonly rankingUnit = computed(() => this.ranking().unit);

  protected readonly unitOptions = computed(() =>
    this.tiles().map((tile) => ({ value: tile.unit, label: tile.name })),
  );

  protected readonly bySeller = computed(() => this.report()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.report()?.byStore ?? []);
}
