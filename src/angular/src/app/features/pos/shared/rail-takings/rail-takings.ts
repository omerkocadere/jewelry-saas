import { Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import type { DisplayCurrency, TenderTotalDto } from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SettlementPipe } from '@shared/money';
import { isPaymentRail, tenderIcon, tenderTone } from '../sale-draft';

/** Today's takings down the two rails, with the money they are read in. */
interface RailSummary {
  readonly currency: DisplayCurrency;
  readonly rows: readonly TenderTotalDto[];
}

/**
 * Today's card and havale for one drawer — how much, and into which account.
 *
 * <p><b>Why the accounts and not just the totals.</b> "Kart: ₺7.101" is half an answer for a shop
 * running two terminals: reconciliation happens against one bank's statement at a time, so a figure
 * that pools Garanti and Kuveyt Türk into a single line cannot be checked against either of them. The
 * split is the whole point of the block — the total was already visible and still left the seller
 * asking which POS the money went through.</p>
 *
 * <p><b>One bank collapses to a name, not a repeated figure.</b> A single-terminal shop would
 * otherwise read the same number twice under two labels, which teaches the eye to skip the second
 * line — and the second line is where the bank's name is.</p>
 *
 * <p><b>Shared by the counter drawer and "Kasam".</b> Both ask the same question of the same day, and
 * two copies would drift: the counter would gain a figure the drawer screen never showed, or the
 * reverse. {@link vaultId} is what differs — null keeps the resource idle, which is how the drawer
 * pays nothing for a panel nobody opened.</p>
 */
@Component({
  selector: 'app-rail-takings',
  imports: [RouterLink, SettlementPipe],
  templateUrl: './rail-takings.html',
})
export class RailTakings {
  private readonly sales = inject(SalesService);
  protected readonly t = injectT();

  protected readonly icon = tenderIcon;
  protected readonly tone = tenderTone;

  /**
   * The drawer to answer for; null asks nothing.
   *
   * <p>Null is not "all drawers": a rails figure with no drawer named would sum every counter the
   * user can reach, which is a different question and one this block does not label itself as
   * answering.</p>
   */
  readonly vaultId = input.required<number | null>();

  /**
   * Today's summary for that drawer.
   *
   * <p>Errors are suppressed rather than toasted: this is secondary to what its hosts are for, and a
   * network blip while a seller glances at the drawer must not throw red over a sale in progress. The
   * block says the summary is missing instead — see {@link failed}, because "no card today" and "we
   * could not ask" are different facts and a blank block would state the wrong one.</p>
   */
  private readonly resource = rxResource({
    params: () => {
      const vaultId = this.vaultId();

      return vaultId === null ? undefined : { vaultId };
    },
    // No From/To: the query defaults both to today, which is the span this block claims.
    stream: ({ params }) => this.sales.getSummary({ VaultId: params.vaultId }, suppressErrors()),
  });

  /**
   * The two instruments whose money is at the bank rather than in the çekmece.
   *
   * <p>Cash and metal are deliberately left out: they are balances elsewhere on both hosts, and a
   * takings figure beside a balance for the same substance is two numbers answering different
   * questions under one heading. The rails have no balance to be confused with.</p>
   *
   * <p>Null rather than an empty list when there is nothing, so the whole block leaves the page: a
   * shop that takes no card should see exactly what it saw before this existed.</p>
   */
  protected readonly takings = computed<RailSummary | null>(() => {
    const summary = this.resource.value();
    if (!summary) return null;

    const rows = summary.byTender
      .filter((total) => isPaymentRail(total.tenderKind) && total.amount !== 0)
      // Biggest first, on `SalesSummary`'s reasoning: which instrument carried the day is the
      // question, and a fixed order means reading every row to answer it.
      .sort((a, b) => b.amount - a.amount);

    return rows.length > 0 ? { currency: summary.currency, rows } : null;
  });

  protected readonly failed = computed(() => this.resource.status() === 'error');
}
