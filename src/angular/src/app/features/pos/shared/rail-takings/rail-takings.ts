import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import type { VaultRailTakingsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SettlementPipe } from '@shared/money';
import { kindLabelKey } from '@shared/valuables/valuable';
import { tenderIcon, tenderTone } from '../sale-draft';

/**
 * Today's card and havale for one drawer — how much, and into which account.
 *
 * <p><b>Why the accounts and not just the totals.</b> "Kart: ₺7.101" is half an answer for a tenant
 * running two terminals: reconciliation happens against one bank's statement at a time, so a figure
 * that pools Garanti and Kuveyt Türk into a single line cannot be checked against either of them. The
 * split is the whole point of the block — the total was already visible and still left the seller
 * asking which POS the money went through.</p>
 *
 * <p><b>One bank collapses to a name, not a repeated figure.</b> A single-terminal tenant would
 * otherwise read the same number twice under two labels, which teaches the eye to skip the second
 * line — and the second line is where the bank's name is.</p>
 *
 * <p><b>Presentational: it owns no request.</b> It used to hold its own resource keyed by a vault id,
 * which is fine for the counter drawer — one drawer, opened on a tap — and wrong for the Kasa screen, where
 * the block is rendered once per card in a list. Six drawers meant six summary requests, each running
 * three aggregates on the server: eighteen round trips to paint one screen. The hosts now ask
 * `getVaultRailTakings` once and hand each card its own slice.</p>
 *
 * <p>Nothing is drawn for a drawer with no rails today: a tenant that takes no card sees exactly what it
 * saw before this block existed. "We could not ask" is a different fact and says so — see
 * {@link failed}.</p>
 */
@Component({
  selector: 'app-rail-takings',
  imports: [RouterLink, SettlementPipe],
  templateUrl: './rail-takings.html',
})
export class RailTakings {
  protected readonly t = injectT();

  protected readonly icon = tenderIcon;
  protected readonly tone = tenderTone;
  protected readonly labelKey = kindLabelKey;

  /**
   * This drawer's rails for the day, or null when it has none.
   *
   * <p>Null rather than an empty list, because the two say different things: the server omits a
   * drawer that took nothing on the rails, and the block leaves the page entirely rather than drawing
   * a heading over nothing.</p>
   */
  readonly takings = input.required<VaultRailTakingsDto | null>();

  /**
   * Whether the host's own ask failed.
   *
   * <p>Said out loud rather than left blank: an empty block reads as "no card today", which is a
   * different fact from "we could not ask". The host owns the request, so it owns this answer too.</p>
   */
  readonly failed = input(false);
}
