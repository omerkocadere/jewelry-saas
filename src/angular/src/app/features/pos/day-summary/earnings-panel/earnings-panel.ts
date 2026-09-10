import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, output } from '@angular/core';
import type { ProfitRankRowDto, ProfitReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, isMaterialFineGrams } from '@shared/money';
import { Explain, LoadError, StatCard, type StatAccent } from '@shared/ui';
import { GoldCoinCatalog, ValuableNamer } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { ProfitRankList } from '../profit-rank-list/profit-rank-list';

/**
 * ⭐ What the counter earned over the period, in has — the half a seller never sees.
 *
 * <p><b>Has rather than lira, and that is the point.</b> A jeweler's position is metal, and lira is
 * only what that metal was worth at the time. A month measured in lira flatters itself every time
 * gold moves, and the shop cannot tell a good month from a rising market.</p>
 *
 * <p><b>Admin only, and this component never enters the DOM for anyone else.</b> The host does not
 * even fetch. Hiding it is an honest UI and never the boundary — the endpoint's policy is.</p>
 *
 * <p><b>The total is split three ways, because they are three trades.</b> A piece off the shelf earns
 * workmanship and negotiation; metal taken in earns the gap under the shop's own milyem; what the
 * drawer pays out earns whatever the rate did while the shop held it. Added into one figure they were
 * indistinguishable, and a good month of craft looked exactly like a good month of holding the right
 * currency.</p>
 *
 * <p>Two tiles carry colour and no others: the total, which is the question the screen is opened to
 * answer, and the variance, which is how that compared to the labels. Their components stay neutral,
 * so the panel has an answer and a supporting cast rather than five tiles shouting at once.</p>
 */
@Component({
  selector: 'app-earnings-panel',
  // The rhythm the sections had before they were lifted out of the page. Every block below used to
  // be a direct child of the screen's own `flex flex-col gap-4`, and a component boundary drops
  // that: an unstyled host is `display: inline`, so the heading, the tiles and the panels below
  // them ended up stacked with nothing between them.
  host: { class: 'flex flex-col gap-4' },
  imports: [DatePipe, Explain, FineGramPipe, LoadError, Message, ProfitRankList, StatCard, Card],
  templateUrl: './earnings-panel.html',
})
export class EarningsPanel {
  protected readonly t = injectT();

  private readonly namer = inject(ValuableNamer);

  // Injected but not read here: the tender ranking names its coins through `ValuableNamer`, and the
  // catalog has to be in flight before the first row paints or every coin renders as "unknown" and
  // then flips.
  private readonly catalog = inject(GoldCoinCatalog);

  readonly report = input.required<ProfitReportDto | null>();

  /** Store names for the ranking, which travels as ids so a renamed branch still reads correctly. */
  readonly stores = input.required<Map<number, string>>();

  readonly failed = input(false);

  /** The host owns the request, so it owns the retry. */
  readonly retry = output<void>();

  /**
   * A signed result, coloured by its direction — red down, green up, nothing at zero.
   *
   * <p>Zero is not a success: a period with no sales would otherwise close in green. And a screen
   * where every tile is coloured is a screen where colour has stopped meaning anything — see
   * <c>stat-accent.ts</c>.</p>
   */
  protected signTone(value: number): StatAccent {
    if (value < 0) return 'error';
    return value > 0 ? 'success' : 'neutral';
  }

  protected readonly totals = computed(() => this.report()?.totals ?? null);

  /**
   * What the period could not score, named exactly — or nothing, when it scored everything.
   *
   * <p><b>Two causes, and they are independent.</b> A fiş rung up while the rate feed was down
   * carries no has figure at all; a line whose valuable had no cost basis could not be measured
   * against one. Either can happen without the other.</p>
   *
   * <p>One string named both counts, so a day with only the second opened
   * <i>"0 fiş satış anında kur olmadığı için…"</i> — a clause about nothing, standing in front of
   * the one that mattered, in the sentence whose entire job is to say precisely what was left out.</p>
   */
  protected readonly incomplete = computed(() => {
    const totals = this.totals();
    if (totals === null) return null;

    const documents = totals.unsealedDocumentCount;
    const lines = totals.uncostedLineCount;

    if (documents > 0 && lines > 0)
      return this.t('reports.profit.incomplete', { documents, lines });
    if (documents > 0) return this.t('reports.profit.incompleteDocuments', { count: documents });
    if (lines > 0) return this.t('reports.profit.incompleteLines', { count: lines });

    return null;
  });
  /**
   * The milyem the period's buying kept and has not earned — or null when it kept none.
   *
   * <p>Its own figure rather than a sixth card, and the difference is not cosmetic: five cards in a
   * row are five terms of one addition, and a jeweler reading a sixth beside them would add it. It
   * is not a term. A period that bought well shows it under the row, apart, and says so.</p>
   *
   * <p>Null at zero for the reason the fiş's is: a period that took in no metal past its own standard
   * kept nothing, and a line reading "0,000" is a sentence about nothing.</p>
   */
  protected readonly finenessSurplus = computed(() => {
    const gap = this.totals()?.finenessSurplus ?? null;

    return isMaterialFineGrams(gap) ? gap : null;
  });

  protected readonly byProduct = computed(() => this.report()?.byProduct ?? []);
  protected readonly bySeller = computed(() => this.report()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.report()?.byStore ?? []);

  /**
   * What the shelf earned — the labelled half, with the drawer's own gains taken out.
   *
   * <p>This is the figure the shop owner's requirement calls <c>AS</c>, and the only one the target
   * variance is measured against: a payout that gained on a rate movement was never labelled, so it
   * has no plan to have beaten.</p>
   */
  protected readonly productProfit = computed(() => {
    const totals = this.totals();
    return totals === null ? 0 : totals.itemProfit - totals.drawerProfit;
  });

  /**
   * Which valuables the shop earned on by taking them in, biggest first.
   *
   * <p>Mapped into the ranking's own shape rather than teaching that component a second one: a
   * valuable has no integer id, so the key falls back to its name, which is unique across the list
   * because the namer produces one string per valuable.</p>
   */
  protected readonly byTender = computed<ProfitRankRowDto[]>(() =>
    (this.report()?.byTender ?? []).map((row) => ({
      id: null,
      label: this.namer.label(row.asset),
      saleCount: row.tenderCount,
      profit: row.profit,
    })),
  );

  /**
   * The best day of the period, so the daily series says something without a chart.
   *
   * <p>A chart was the obvious answer and is the wrong one: a shop owner asking "kaç has kazandık"
   * wants the total and the one day that stands out, and a sparkline of eleven bars at 375 px is
   * decoration.</p>
   */
  protected readonly bestDay = computed(() => {
    const days = this.report()?.daily ?? [];
    if (days.length === 0) return null;

    return days.reduce((best, day) => (day.totalProfit > best.totalProfit ? day : best));
  });

  /** Days with any activity — the denominator the reader assumes when they see a best day. */
  protected readonly dayCount = computed(() => this.report()?.daily.length ?? 0);
}
