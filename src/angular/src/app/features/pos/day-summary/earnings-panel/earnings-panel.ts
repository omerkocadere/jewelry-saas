import { Component, computed, input, output } from '@angular/core';
import type { ProfitReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { Explain, LoadError, StatCard } from '@shared/ui';
import { Message } from 'primeng/message';
import { ProfitAmounts } from '../../shared/profit-amounts/profit-amounts';
import { ProfitRankList } from '../profit-rank-list/profit-rank-list';

/**
 * ⭐ What the counter earned over the period — işlem kârı, per unit — the half a seller never sees.
 *
 * <p><b>Per unit, never added.</b> Gold fişler earn has altın, silver ones has gümüş, and a watch
 * earns money in the currency it was bought in. The report sends one row per unit and this draws
 * them side by side; a total across units would be a number with no unit.</p>
 *
 * <p><b>Admin only, and this component never enters the DOM for anyone else.</b> The host does not
 * even fetch. Hiding it is an honest UI and never the boundary — the endpoint's policy is.</p>
 */
@Component({
  selector: 'app-earnings-panel',
  // The rhythm the sections had before they were lifted out of the page. Every block below used to
  // be a direct child of the screen's own `flex flex-col gap-4`, and a component boundary drops
  // that: an unstyled host is `display: inline`, so the heading, the tiles and the panels below
  // them ended up stacked with nothing between them.
  host: { class: 'flex flex-col gap-4' },
  imports: [Explain, LoadError, Message, ProfitAmounts, ProfitRankList, StatCard],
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

  protected readonly bySeller = computed(() => this.report()?.bySeller ?? []);
  protected readonly byStore = computed(() => this.report()?.byStore ?? []);
}
