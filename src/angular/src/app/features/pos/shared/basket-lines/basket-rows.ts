import type { DisplayCurrency, PriceBasis, SettlementUnit, ValuableKind } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { formatMoney } from '@shared/money';
import {
  isCountedInPieces,
  isPricedAtPar,
  quantitySuffixKey,
  ValuableNamer,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import {
  cardSettlement,
  itemAsset,
  pricingOf,
  monthlyInstalmentOf,
  settlesAtABank,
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
  /**
   * What the drawer can still give once the basket is counted — the giving side's cap on "+". The
   * taking side ignores it: what a drawer receives is never bounded by what it holds.
   */
  readonly stock: ValuableStock;
}

/** The stepper a row counted and priced per piece gets — see {@link BasketRow.step}. */
function stepOf(
  asset: ValuableRef | null,
  line: { quantity: number; basis: PriceBasis },
  canIncrease: (asset: ValuableRef) => boolean,
): BasketRow['step'] {
  if (asset === null || !isCountedInPieces(asset.kind) || line.basis !== 'PerUnit') return null;

  return { canIncrease: canIncrease(asset), canDecrease: line.quantity > 1 };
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
      step: stepOf(asset, line, (held) => context.stock.quantityOf(held) >= 1),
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

    // A rail by its instrument, then where it went: "Kart · Kuveyt Türk POS". Metal and counter cash
    // by what they are and nothing more — "Sarrafiye · Eski Tam" and "Gram Altın · 14K Gram Altın"
    // said the kind twice, and on a phone the half that got truncated was the coin.
    const rail = settlesAtABank(line.tenderKind);

    return {
      index,
      label: rail ? context.t(`sale.tenderKind.${line.tenderKind}`) : line.label,
      sublabel: rail ? (line.bankAccountLabel ?? line.label) : null,
      quantity: quantityOf(tenderAsset(line), line, context),
      rate: rateOf(pricing.unitPrice, tenderValuableKind(line.tenderKind), line.currency, context),
      // What this line settles of the fiş: the figure the seller typed, on a card as much as on
      // cash. The commission shows up in `cardNote` below, not here.
      total: money(pricing.amount, context),
      instalments: instalmentNote(line, settlement?.charged ?? pricing.amount, context),
      cardNote: cardNote(settlement, pricing.amount, context),
      step: rail ? null : stepOf(tenderAsset(line), line, () => true),
    };
  });
}

/**
 * The rows the last change entered — appended, or grown in place — by index.
 *
 * <p>What a basket lights up, so the line a tap landed on is found at a glance among ten. Compared
 * on what the row says, not on the objects: every change rebuilds every row.</p>
 *
 * <p><b>Nothing on a removal.</b> The rows after a removed one move up an index and so differ from
 * whatever sat there before; lighting them would point at lines nobody touched. Nothing on the first
 * paint either — a basket that is already there was not just entered. And the stepper is left out
 * of the comparison: a "+" greying because the drawer ran dry is not this row changing.</p>
 */
export function changedRows(
  previous: readonly BasketRow[] | null,
  next: readonly BasketRow[],
): number[] {
  if (previous === null || next.length < previous.length) return [];

  return next
    .filter((row, i) => previous[i] === undefined || says(row) !== says(previous[i]))
    .map((row) => row.index);
}

/** Both baskets' rows, as one screen draws them. */
export interface BasketRows {
  readonly items: readonly BasketRow[];
  readonly tenders: readonly BasketRow[];
}

/** A row named as just entered, and which change named it — so the same row named twice shows twice. */
export interface Entered {
  readonly row: BasketRow;
  readonly seq: number;
}

/**
 * The row the last change landed on, in either basket — what a phone confirms above its bar, where
 * the line itself is under a tray and out of view.
 *
 * <p>{@link changedRows}' reading of "entered". A change that entered nothing — a removal, or rows
 * rebuilt the same — keeps the last one as it was, the same object, so a confirmation already on
 * screen is not started over.</p>
 */
export function lastEntered(
  previous: BasketRows | null,
  next: BasketRows,
  last: Entered | null,
): Entered | null {
  const row =
    lastOf(changedRows(previous?.items ?? null, next.items), next.items) ??
    lastOf(changedRows(previous?.tenders ?? null, next.tenders), next.tenders);

  return row === null ? last : { row, seq: (last?.seq ?? 0) + 1 };
}

function lastOf(indexes: readonly number[], rows: readonly BasketRow[]): BasketRow | null {
  return indexes.length === 0 ? null : rows[indexes[indexes.length - 1]];
}

/** Everything a row prints, as one comparable value. */
function says(row: BasketRow): string {
  return [
    row.label,
    row.sublabel,
    row.quantity,
    row.rate,
    row.total,
    row.cardNote,
    row.instalments,
  ].join('\u0000');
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
