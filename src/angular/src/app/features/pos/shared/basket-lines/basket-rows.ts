import type { DisplayCurrency, SettlementUnit, ValuableKind } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { formatMoney } from '@shared/money';
import {
  isPricedAtPar,
  quantitySuffixKey,
  ValuableNamer,
  type ValuableRef,
} from '@shared/valuables/valuable';
import {
  cardSettlement,
  itemAsset,
  pricingOf,
  monthlyInstalmentOf,
  tenderAsset,
  tenderValuableKind,
  type CardSettlement,
  type DraftItem,
  type DraftTender,
} from '../sale-draft';
import type { BasketRow } from './basket-lines';

/**
 * What a draft line needs from its screen before it can be drawn.
 *
 * <p>Passed in rather than injected: these are pure functions so that the mapping sits beside
 * {@link BasketRow} — the type whose every field they fill — instead of inside whichever component
 * happens to render it. They were in `PosScreen`, one file away from the interface, which meant
 * adding a field to a row was an edit in two places that had to agree.</p>
 */
export interface BasketRowContext {
  /** The document's own money: what a rate is measured against, and what every total is printed in. */
  readonly currency: DisplayCurrency;
  readonly locale: string;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * The sell basket, with every decision already made.
 *
 * <p>The template renders these and decides nothing. It used to call four methods per row — what the
 * quantity is counted in, whether a rate is worth printing, twice over for the two baskets — and each
 * ran again on every change detection, for figures that only move when a line is added or dropped.
 * Naming a valuable is not free either: it reaches the coin catalog.</p>
 */
export function toItemRows(lines: readonly DraftItem[], context: BasketRowContext): BasketRow[] {
  return lines.map((line, index) => {
    const asset = itemAsset(line);
    // Resolved once. Under `Lot` the unit price is derived, so asking for it separately would re-run
    // the same division for every figure the row prints.
    const pricing = pricingOf(line);

    return {
      index,
      label: line.label,
      sublabel: null,
      // Barcoded stock is one physical piece — which is why `pricingOf` fixes its quantity at 1, and
      // why saying "1" out loud beside the price adds nothing.
      quantity: asset === null ? null : quantityOf(asset, line, context),
      rate: rateOf(pricing.unitPrice, asset?.kind ?? null, line.currency, context),
      total: money(pricing.amount, context),
      instalments: null,
      cardNote: null,
    };
  });
}

/** The takings basket, on the same terms as {@link toItemRows}. */
export function toTenderRows(
  lines: readonly DraftTender[],
  context: BasketRowContext,
): BasketRow[] {
  return lines.map((line, index) => {
    // Both resolved once for the whole row. Every figure below reads one of them, and computing them
    // per figure was as many chances for the charge printed under a row to disagree with the run
    // printed above it.
    const pricing = pricingOf(line);
    const settlement = cardSettlement(
      pricing.amount,
      line.card?.commissionRate ?? null,
      line.card?.bearer ?? null,
    );

    return {
      index,
      // The instrument, then where it went: "Kart · Kuveyt Türk POS".
      label: context.t(`sale.tenderKind.${line.tenderKind}`),
      sublabel: line.bankAccountLabel ?? line.label,
      quantity: quantityOf(tenderAsset(line), line, context),
      rate: rateOf(pricing.unitPrice, tenderValuableKind(line.tenderKind), line.currency, context),
      // What this line settles of the fiş: the figure the seller typed, on a card as much as on
      // cash. The commission shows up in `cardNote` below, not here.
      total: money(pricing.amount, context),
      instalments: instalmentNote(line, settlement?.charged ?? pricing.amount, context),
      cardNote: cardNote(settlement, pricing.amount, context),
    };
  });
}

/**
 * The card figure the row's own total does not state, or null when there is none.
 *
 * <p>Which figure that is depends on who bears the fee, because the total is what the line settles
 * and exactly one side of it moves:</p>
 * <ul>
 *   <li><b>Customer bears</b> — the terminal is given more than the goods came to. The seller has to
 *   key that in, so it is the figure that matters and it is printed.</li>
 *   <li><b>Store bears</b> — the terminal is given the total itself, and it is the bank's deposit
 *   that falls short. Printing "Çekilen 1.000" beside a total of 1.000 would say nothing; what the
 *   shop has not been told yet is that only 975 arrives.</li>
 * </ul>
 *
 * <p>Null when there is no commission at all — then all three figures agree and any of them repeated
 * under the row is noise.</p>
 */
function cardNote(
  settlement: CardSettlement | null,
  settles: number,
  context: BasketRowContext,
): string | null {
  if (settlement === null) return null;

  return settlement.charged !== settles
    ? `${context.t('sale.cardChargedShort')} ${money(settlement.charged, context)}`
    : `${context.t('sale.cardNetToStore')} ${money(settlement.netToStore, context)}`;
}

/**
 * The run and its monthly figure, or null on anything that is not a card split over months.
 *
 * <p>Divides the <b>charged</b> amount, not the line: on a customer-borne card the terminal was given
 * more than the goods came to, and it is the charge the bank splits into months. The caller falls back
 * to the line where there is no commission, so a 0% run still prints its monthly figure — that number
 * is what the customer asked about and it does not depend on anyone taking a cut.</p>
 */
function instalmentNote(
  line: DraftTender,
  charged: number,
  context: BasketRowContext,
): string | null {
  const monthly = monthlyInstalmentOf(charged, line.card?.instalments ?? null);

  return monthly === null
    ? null
    : `${line.card?.instalments} ${context.t('sale.instalmentsShort')} × ${money(monthly, context)}`;
}

/**
 * How much of the substance the row is for, or null when that is the total said twice.
 *
 * <p>Money in the fiş's own currency is the case: there is no rate against itself, so the row would
 * print "₺772,00" immediately above "₺772,00". It is also the commonest row there is — every cash,
 * havale and card line — so the repetition was on nearly every screen the seller looked at. Foreign
 * money keeps its quantity, because "$100,00 × ₺41,20" is three facts and the total is one.</p>
 */
function quantityOf(
  asset: ValuableRef,
  line: { quantity: number; currency: SettlementUnit | null },
  context: BasketRowContext,
): string | null {
  return isPricedAtPar(asset.kind, line.currency, context.currency)
    ? null
    : context.namer.quantity(asset, line.quantity);
}

/**
 * The rate beside a quantity, or null when there is none worth printing.
 *
 * A lira against a lira is 1, every time — see {@link isPricedAtPar}. "1.000,00 ₺ × 1,00 ₺" is the
 * same figure twice with a multiplication sign between them, and it is the commonest row there is.
 */
function rateOf(
  unitPrice: number,
  kind: ValuableKind | null,
  currency: SettlementUnit | null,
  context: BasketRowContext,
): string | null {
  if (kind !== null && isPricedAtPar(kind, currency, context.currency)) return null;

  // "10,00 gr × ₺6.000,00" was read as the day's gold price — a jeweler seeing a bare figure beside
  // a weight assumes the has rate, and on this fiş the two were ₺6.000 and ₺7.000. The denominator
  // says which one it is: it is what the seller agreed per gram on the scale, not per gram of has.
  const per = kind === null ? null : quantitySuffixKey(kind);
  const price = money(unitPrice, context);

  return per === null ? price : `${price}/${context.t(per)}`;
}

/** The document's money — the same rule the `settlement` pipe renders the totals with. */
function money(value: number, context: BasketRowContext): string {
  return formatMoney(value, context.locale, context.currency);
}
