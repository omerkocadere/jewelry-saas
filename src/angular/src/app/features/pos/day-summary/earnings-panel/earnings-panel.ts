import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import type { ProfitReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe } from '@shared/money';
import { Explain, LoadError, StatCard, type StatAccent } from '@shared/ui';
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
 * <p>Two tiles carry colour and no others: the total, which is the question the screen is opened to
 * answer, and the variance, which is how that compared to the labels. Their components stay neutral,
 * so the panel has an answer and a supporting cast rather than four tiles shouting at once.</p>
 */
@Component({
  selector: 'app-earnings-panel',
  // The rhythm the sections had before they were lifted out of the page. Every block below used to
  // be a direct child of the screen's own `flex flex-col gap-4`, and a component boundary drops
  // that: an unstyled host is `display: inline`, so the heading, the tiles and the panels below
  // them ended up stacked with nothing between them.
  host: { class: 'flex flex-col gap-4' },
  imports: [DatePipe, Explain, FineGramPipe, LoadError, Message, ProfitRankList, StatCard],
  templateUrl: './earnings-panel.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EarningsPanel {
  protected readonly t = injectT();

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
  protected readonly byProduct = computed(() => this.report()?.byProduct ?? []);
  protected readonly bySeller = computed(() => this.report()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.report()?.byStore ?? []);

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
