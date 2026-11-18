import { formatNumber } from '@angular/common';
import type { DisplayCurrency, LegDto, LegKind, SaleKind, ValuableRefDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import {
  compareEarningUnits,
  fineMetalUnit,
  formatFine,
  formatMoney,
  isMetalUnit,
  roundAwayFromZero,
  type CurrencyUnit,
  type MetalUnit,
} from '@shared/money';
import {
  formatUnitPrice,
  isPricedAtPar,
  kindLabelKey,
  type ValuableNamer,
} from '@shared/valuables/valuable';

/**
 * Which way a leg crossed the counter, from the tenant's side.
 *
 * <p>Lower-case and local rather than the generated `LegDirection`, because a template compares it
 * and a screen groups by it — the two columns a jeweler reads a fiş by are "çıkan" and "giren".</p>
 */
export type LegSide = 'in' | 'out';

/**
 * The two-letter code a jeweler reads a leg by — AS, NG, HG, CA.
 *
 * <p><b>Derived, never stored.</b> It is a display convention over facts the leg already holds: what
 * kind of leg it is, which way it went and what it is made of. Putting it in the domain would invent
 * a third taxonomy beside `VaultMovementType` and `TenderKind`, and the three would drift.</p>
 *
 * <p>The letters live in the i18n catalog: they are Turkish abbreviations (Altın Satış, Nakit Giriş,
 * Cari Alacak) and an English fiş wants different ones.</p>
 */
export type LegCode =
  | 'productOut'
  | 'coinOut'
  | 'goldOut'
  | 'barOut'
  | 'jewelleryOut'
  | 'cashOut'
  | 'payableOut'
  | 'cashIn'
  | 'cardIn'
  | 'transferIn'
  | 'coinIn'
  | 'goldIn'
  | 'barIn'
  | 'jewelleryIn'
  | 'receivableIn';

/**
 * What a fixed-cost piece cost and fetched, in the currency it was bought in.
 *
 * <p><b>The sale is the cost plus the profit, not the line amount.</b> A watch bought for €100 and
 * sold for ₺9.000 while the euro stood at 45 fetched €200: the server converted the line into the
 * piece's own currency before it took the cost away, and the leg carries the two figures that
 * conversion produced. Printing the lira amount beside a euro cost would ask the reader to do it
 * again, with a rate the page does not show.</p>
 */
export interface FixedCostLine {
  readonly currency: DisplayCurrency;
  readonly cost: number;
  readonly sale: number;
  readonly profit: number;
}

/** One leg as a screen draws it, with every decision already made. The template decides nothing. */
export interface LegRow {
  /** Unique within one transaction — `item:12`, `tender:7`, `residual:418`. */
  readonly id: string;
  readonly kind: LegKind;
  readonly direction: LegSide;
  readonly code: LegCode;
  /** The letters themselves — "AS". */
  readonly codeText: string;
  /** What the letters stand for — "Altın satış" — for a screen reader and for a reader who asks. */
  readonly codeName: string;
  readonly label: string;
  /** The substance under a tender's instrument — "Kart · Türk Lirası". */
  readonly sublabel: string | null;
  /** The line's money, or a residual in its own register. Null on a movement with no price. */
  readonly amount: string | null;
  /**
   * How much of the thing crossed — "2,60 gr", "2 adet", "$100,00".
   *
   * <p>Null wherever it would only repeat the amount: one piece off the shelf, a debt, and money in
   * the fiş's own currency. The quantity arrives already written out, because what a thing is
   * counted in depends on what it is, and {@link ValuableNamer.quantity} is where that rule lives.</p>
   */
  readonly quantity: string | null;
  /**
   * What the counter agreed per unit — "3.846,15 ₺/gr" — or null where there is no rate to speak of.
   *
   * <p>The denominator is written because a bare figure beside a weight is read as the day's has
   * rate, and on a hurda line the two are routinely a thousand lira apart.</p>
   */
  readonly unitPrice: string | null;
  /**
   * A card's own terms, one line each: the run, and what the terminal was charged.
   *
   * <p>Each only when it says something the amount does not. The customer's copy has to state the
   * charge: on a customer-borne card the slip was larger than the goods, and a fiş that said ₺1.000
   * beside a statement reading ₺1.025,64 explained nothing. What the bank deposits has no line of
   * its own because it is the amount: the server writes a card leg's amount as its net.</p>
   */
  readonly cardNotes: readonly string[];
  /**
   * What the tenant's own rules said a tender was worth, when the counter agreed something else —
   * "Standart alışın: 10.374,00 ₺" beside a line taken at 10.000.
   */
  readonly standardNote: string | null;
  /**
   * What the leg was worth in the fiş's own metal, as a magnitude; the direction says which side of
   * the difference it sits on.
   *
   * <p>Null when nothing could value it, on a fixed-cost fiş, and for a reader the server withheld it
   * from. <b>Absent, never zero</b> — unknown is not nothing, and a withheld value is not a
   * placeholder either: the row simply has no has line.</p>
   */
  readonly fineValue: number | null;
  /** {@link fineValue} in words — "1,71 has", "45,00 has gümüş". */
  readonly fine: string | null;
  /** A fixed-cost piece's cost, sale and profit; null on every other leg and for a seller. */
  readonly fixedCost: FixedCostLine | null;
  /**
   * Where the leg is when it is not in the drawer the screen is about — "Raf" for a piece off the
   * shelf, the bank account a card landed in, "Cari" for what was left on the customer's account.
   *
   * <p>A fiş is shown whole, so some of its legs never touched this drawer. Naming the place is what
   * lets the reader see that without the screen hiding a line the fiş needs to balance.</p>
   */
  readonly place: string | null;
}

/**
 * What a leg needs from its screen before it can be drawn.
 *
 * <p><b>No currency.</b> A leg names its own money in `amountUnit` — on a fiş that is the fiş's
 * currency on every item and tender — so the screen has nothing to add, and a drawer's history,
 * which lists fişler of several currencies side by side, has no single one to give.</p>
 */
export interface LegRowContext {
  /** The drawer the screen is about. A leg anywhere else carries a {@link LegRow.place}. */
  readonly vaultId: number;
  /** The metal the has values are in — see {@link fineUnitOf}. Null when there is none. */
  readonly metal: MetalUnit | null;
  readonly locale: string;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * The register a fiş of this kind counts has in, or null for a fixed-cost fiş, which counts none.
 *
 * <p>The client half of `SaleKindExtensions.ToFineMetal`. A silver fiş's figures are has gümüş and
 * never has altın; a watch has no has value at all.</p>
 */
export function fineUnitOf(kind: SaleKind): MetalUnit | null {
  return kind === 'FixedCost' ? null : fineMetalUnit(kind);
}

/**
 * The legs, in the order they came — the document's order is the only order there is.
 *
 * <p>Legs carry no time of their own. The server writes a fiş's items, then its tenders, then what
 * was left on the account, which is the order the counter entered them in and the order a jeweler
 * reads a fiş back.</p>
 */
export function toLegRows(legs: readonly LegDto[], context: LegRowContext): LegRow[] {
  return legs.map((leg) => toLegRow(leg, context));
}

function toLegRow(leg: LegDto, context: LegRowContext): LegRow {
  const { t } = context;
  const code = codeOf(leg);
  // Null where the leg carries no money: a movement, or a debt in has. Such a leg has no rate, no
  // card and no standard to write out either, so the helpers below skip it.
  const currency = currencyOf(leg);
  const atPar = isAtPar(leg, currency);

  return {
    id: leg.id,
    kind: leg.kind,
    direction: leg.direction === 'In' ? 'in' : 'out',
    code,
    codeText: t(`legs.code.${code}`),
    codeName: t(`legs.codeName.${code}`),
    label: labelOf(leg, context),
    sublabel: sublabelOf(leg, context),
    amount: amountOf(leg, context),
    quantity: atPar ? null : quantityOf(leg, context),
    unitPrice: atPar ? null : unitPriceOf(leg, currency, context),
    cardNotes: cardNotesOf(leg, currency, context),
    standardNote: standardNoteOf(leg, currency, context),
    fineValue: leg.fineValue,
    fine: fineOf(leg, context),
    fixedCost: fixedCostOf(leg),
    place: placeOf(leg, context),
  };
}

/**
 * What the leg is called.
 *
 * <p>A product carries no valuable, so its snapshot columns name it. A debt is named by who owes whom,
 * which is what the customer reads it for.</p>
 *
 * <p><b>A money tender has two axes and prints both</b> — the instrument the seller pressed, then the
 * money it was in: "Kart · Türk Lirası", "Nakit · Dolar". A metal tender has one: the instrument
 * <i>is</i> the substance, so it is named by what it is — "14K Hurda Altın", "Çeyrek" — rather than
 * "Hurda Altın · 14K Hurda Altın".</p>
 */
function labelOf(leg: LegDto, { namer, t }: LegRowContext): string {
  switch (leg.kind) {
    case 'Product':
      return leg.productName ? `${leg.productCode} · ${leg.productName}` : (leg.productCode ?? '');
    case 'Tender':
      if (leg.tenderKind !== null && (isMoneyTender(leg) || leg.asset === null)) {
        return t(kindLabelKey(leg.tenderKind));
      }

      return leg.asset ? namer.label(leg.asset) : '';
    case 'Receivable':
      return t('legs.receivable');
    case 'Payable':
      return t('legs.payable');
    case 'DrawerItem':
    case 'VaultMovement':
      return leg.asset ? namer.label(leg.asset) : '';
  }
}

/** A tender made of money — cash, a card slip or a wire — as opposed to metal over the counter. */
function isMoneyTender(leg: LegDto): boolean {
  return leg.kind === 'Tender' && leg.asset?.kind === 'Cash';
}

/** The money under a money tender's instrument — "Türk Lirası" under "Kart". See {@link labelOf}. */
function sublabelOf(leg: LegDto, { namer }: LegRowContext): string | null {
  return isMoneyTender(leg) && leg.asset !== null ? namer.label(leg.asset) : null;
}

/**
 * The letters, by what kind of leg it is and what it is made of.
 *
 * <p>Cash leaving is a <i>çıkış</i>, not a sale: it is the change or the payout on a fiş the tenant is
 * buying on, and calling it a sale would put a purchase in the day's sales figures. A tender is read
 * by the instrument the seller pressed, which is the axis the customer's copy reads by.</p>
 */
function codeOf(leg: LegDto): LegCode {
  switch (leg.kind) {
    case 'Product':
      return 'productOut';
    case 'Receivable':
      return 'receivableIn';
    case 'Payable':
      return 'payableOut';
    case 'Tender':
      if (leg.tenderKind === 'CreditCard') return 'cardIn';
      if (leg.tenderKind === 'BankTransfer') return 'transferIn';
      return substanceCode(leg.asset, 'in');
    case 'DrawerItem':
    case 'VaultMovement':
      return substanceCode(leg.asset, leg.direction === 'In' ? 'in' : 'out');
  }
}

function substanceCode(asset: ValuableRefDto | null, side: LegSide): LegCode {
  const incoming = side === 'in';

  switch (asset?.kind) {
    case 'GoldCoin':
      return incoming ? 'coinIn' : 'coinOut';
    case 'Gold':
      return incoming ? 'goldIn' : 'goldOut';
    case 'SilverBar':
      return incoming ? 'barIn' : 'barOut';
    // Unbarcoded goods taken in on a purchase, or leaving as a piece is labelled. Named, because
    // the default below is cash — and a kilo of bracelets read as "nakit giriş" in a drawer's history.
    case 'GoldJewelry':
      return incoming ? 'jewelleryIn' : 'jewelleryOut';
    default:
      return incoming ? 'cashIn' : 'cashOut';
  }
}

/**
 * The money a leg's figures are written in — its amount's unit — or null when the leg has no amount
 * in money.
 *
 * <p>On a fiş every item and tender is written in the fiş's own currency, so this <i>is</i> the fiş's
 * currency. A movement carries no amount, and a debt left in has is not money.</p>
 */
function currencyOf(leg: LegDto): CurrencyUnit | null {
  const unit = leg.amountUnit;

  return leg.amount === null || unit === null || isMetalUnit(unit) ? null : unit;
}

/** An amount in its own register: money with its symbol, a has debt in has. */
function amountOf(leg: LegDto, { locale, t }: LegRowContext): string | null {
  const unit = leg.amountUnit;

  if (leg.amount === null || unit === null) return null;

  return isMetalUnit(unit)
    ? formatFine(leg.amount, unit, locale, t)
    : formatMoney(leg.amount, locale, unit);
}

/**
 * Money in the leg's own currency, with an amount beside it that already says how much.
 *
 * <p><b>Money has no rate against itself.</b> The unit price could only ever read 1,00 — the POS
 * dialog hides it for exactly that reason, and a fiş that printed it would disagree with the screen
 * that produced it. Foreign cash keeps both: "doları 41'den aldım" is the entire content of that
 * line. A movement with no amount keeps its quantity, since then it is the only figure there is.</p>
 */
function isAtPar(leg: LegDto, currency: CurrencyUnit | null): boolean {
  return (
    leg.asset !== null &&
    currency !== null &&
    isPricedAtPar(leg.asset.kind, leg.asset.currency, currency)
  );
}

/** How much of the thing crossed, in its own unit. A product and a debt carry no valuable to count. */
function quantityOf(leg: LegDto, { namer }: LegRowContext): string | null {
  return leg.asset === null ? null : namer.quantity(leg.asset, leg.quantity);
}

/**
 * What the counter agreed per unit, with the unit it was per — "/gr", "/adet", or nothing for foreign
 * money, whose rate is per unit of itself. Null where there is no rate.
 */
function unitPriceOf(
  leg: LegDto,
  currency: CurrencyUnit | null,
  { locale, t }: LegRowContext,
): string | null {
  if (leg.asset === null || leg.unitPrice === null || currency === null) return null;

  return formatUnitPrice(leg.unitPrice, leg.asset.kind, currency, locale, t);
}

/**
 * The tenant's standard for a tender, only when the counter agreed something else. Equal figures
 * printed twice say nothing, and cash in the tenant's own money is always equal.
 */
function standardNoteOf(
  leg: LegDto,
  currency: CurrencyUnit | null,
  { locale, t }: LegRowContext,
): string | null {
  if (leg.standardAmount === null || leg.standardAmount === leg.amount || currency === null) {
    return null;
  }

  return `${t('sale.standardBuy')}: ${formatMoney(leg.standardAmount, locale, currency)}`;
}

/**
 * {@link LegRow.cardNotes}.
 *
 * <p><b>No "after commission" line.</b> A card leg's amount is the tender's `LineAmount`, which the
 * server sets to `CardSettlement.Net` — so the net always equals the amount and a line for it could
 * never print. A store-borne card says what it says through the charge: ₺1.950 on the row, "charged
 * ₺2.000" under it.</p>
 */
function cardNotesOf(
  leg: LegDto,
  currency: CurrencyUnit | null,
  { locale, t }: LegRowContext,
): string[] {
  const card = leg.card;
  if (card === null || currency === null) return [];

  const money = (value: number) => formatMoney(value, locale, currency);
  const amount = leg.amount ?? 0;
  const notes: string[] = [];

  if (card.instalments > 1) notes.push(`${card.instalments} ${t('sale.instalmentsShort')}`);

  if (card.charged !== amount) {
    // The rate only where the customer paid it. A cut the tenant bore is the tenant's cost of taking a
    // card, and printing it on a customer's receipt volunteers the tenant's banking terms.
    const rate =
      card.bearer === 'Customer' && card.commissionRate !== null
        ? ` (${t('sale.commissionRate')} %${formatNumber(card.commissionRate, locale, '1.2-2')})`
        : '';

    notes.push(`${t('sale.cardCharged')}: ${money(card.charged)}${rate}`);
  }

  return notes;
}

/** {@link LegRow.fine}: the has value with its metal, when there is one to write and a metal to write it in. */
function fineOf(leg: LegDto, { metal, locale, t }: LegRowContext): string | null {
  return leg.fineValue === null || metal === null
    ? null
    : formatFine(leg.fineValue, metal, locale, t);
}

function fixedCostOf(leg: LegDto): FixedCostLine | null {
  if (leg.costAmount === null || leg.costCurrency === null || leg.profit === null) return null;

  return {
    currency: leg.costCurrency,
    cost: leg.costAmount,
    sale: roundAwayFromZero(leg.costAmount + leg.profit, 2),
    profit: leg.profit,
  };
}

function placeOf(leg: LegDto, { vaultId, t }: LegRowContext): string | null {
  if (leg.vaultId === vaultId) return null;

  switch (leg.kind) {
    case 'Product':
      return t('legs.place.shelf');
    case 'Receivable':
    case 'Payable':
      return t('legs.place.account');
    default:
      // An account removed since the fiş names nothing; the leg still has to say it was elsewhere.
      return leg.vaultName ?? t('legs.place.unknown');
  }
}

/** The has that went out and the has that came in — the two sides of a metal fiş. */
export interface LegTotals {
  readonly outgoing: number | null;
  readonly incoming: number | null;
}

/**
 * Σ has(çıkan) and Σ has(giren): the two figures a metal fiş's profit is the difference of.
 *
 * <p><b>The difference itself is not taken here.</b> The fiş stores its own profit, folded once when
 * it was written, and that stored figure is the one the fiş, the list and the report all print — a
 * second subtraction on the client would be a second place for the rule to live.</p>
 *
 * <p><b>All or nothing.</b> A side with one unvalued leg has no total: a partial sum would be a figure
 * that looks like a side and is not one. Rounded the way `ValuationMath` rounds.</p>
 */
export function legTotals(rows: readonly LegRow[]): LegTotals {
  return {
    outgoing: fineSum(rows.filter((row) => row.direction === 'out')),
    incoming: fineSum(rows.filter((row) => row.direction === 'in')),
  };
}

/** {@link LegTotals} written out in the fiş's own metal — "1,71 has" — each side null without a total. */
export interface FormattedLegTotals {
  readonly outgoing: string | null;
  readonly incoming: string | null;
}

/**
 * {@link legTotals}, each side with its metal: what a fiş's has subtraction prints under the legs.
 *
 * <p>The fiş and a drawer's history both write Çıkan and Giren this way, and each had its own copy of
 * the sum-then-format. Whether a side without a total prints a word or the block prints nothing is the
 * caller's to decide.</p>
 */
export function formattedLegTotals(
  rows: readonly LegRow[],
  metal: MetalUnit,
  locale: string,
  t: TranslateFn,
): FormattedLegTotals {
  const { outgoing, incoming } = legTotals(rows);
  const fine = (value: number | null) =>
    value === null ? null : formatFine(value, metal, locale, t);

  return { outgoing: fine(outgoing), incoming: fine(incoming) };
}

function fineSum(rows: readonly LegRow[]): number | null {
  let total = 0;

  for (const row of rows) {
    if (row.fineValue === null) return null;
    total += row.fineValue;
  }

  return roundAwayFromZero(total, 3);
}

/** What a fixed-cost fiş's pieces cost and fetched in one currency. */
export interface FixedCostTotal {
  readonly currency: DisplayCurrency;
  readonly cost: number;
  readonly sale: number;
}

/**
 * A fixed-cost fiş's pieces, added up per currency: what they cost and what they fetched.
 *
 * <p>Per currency and never across: a €100 watch and a ₺500 strap are "€100 · ₺500" of cost, not a
 * sum in either. Only the pieces count — change handed back on a watch is part of the settlement.
 * The profit is not added up here: the document stores it per currency, and that is what is
 * printed.</p>
 *
 * <p>Null when any piece carries no figures, which is what a seller's payload looks like.</p>
 */
export function fixedCostTotals(rows: readonly LegRow[]): FixedCostTotal[] | null {
  const totals = new Map<DisplayCurrency, FixedCostTotal>();

  for (const row of rows) {
    if (row.kind !== 'Product') continue;

    const line = row.fixedCost;
    if (line === null) return null;

    const sum = totals.get(line.currency);

    totals.set(line.currency, {
      currency: line.currency,
      cost: roundAwayFromZero((sum?.cost ?? 0) + line.cost, 2),
      sale: roundAwayFromZero((sum?.sale ?? 0) + line.sale, 2),
    });
  }

  return [...totals.values()].sort((a, b) => compareEarningUnits(a.currency, b.currency));
}
