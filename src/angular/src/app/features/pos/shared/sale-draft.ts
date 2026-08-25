import { computed, signal, type Signal } from '@angular/core';
import type {
  DisplayCurrency,
  SaleItemInput,
  SaleTenderInput,
  SettlementUnit,
  TenderKind,
  ValuableKind,
} from '@core/api/models';
import { kindIcon, kindTone, type ValuableRef } from '@shared/valuables/valuable';

/**
 * One line in the basket, plus the label the screen prints for it.
 *
 * The label is carried rather than derived on every render: naming a coin needs the catalog, and a
 * list that resolved it per row would flip from "unknown" to the real name as the catalog lands.
 */
export interface DraftItem extends SaleItemInput {
  readonly label: string;
}

export interface DraftTender extends SaleTenderInput {
  readonly label: string;
}

/**
 * The basket, while the seller is still filling it.
 *
 * <p>Lives on the phone, not on the server — that is why there is no draft document. Nothing is
 * written until "fişi tamamla", so a closed tab loses a basket rather than leaving a drawer movement
 * nobody can explain.</p>
 *
 * <p><b>The arithmetic mirrors the backend's `SaleTotals` exactly, including its sign.</b> Positive
 * means the customer owes. This is the number under the seller's thumb all the way through the sale,
 * so it has to be the same number the server will compute — a screen that disagreed with the fiş it
 * produced would be worse than one that showed nothing.</p>
 */
export class SaleDraft {
  readonly vaultId = signal<number | null>(null);
  readonly customerId = signal<number | null>(null);

  /**
   * The register the residual is left in — the document's money, or grams of fine gold.
   *
   * <p>Null means money. A jeweler says which out loud — "kalan 20 gram olsun" — because gold moves
   * and the choice decides which side of the counter that exposure lands on. It cannot be inferred
   * from the basket, so it is asked.</p>
   */
  readonly currentAccountUnit = signal<SettlementUnit | null>(null);
  readonly customerName = signal<string | null>(null);
  readonly notes = signal('');

  /**
   * The money this fiş is written in — the shop's, supplied by the screen.
   *
   * <p>This used to be `signal<DisplayCurrency>('TRY')` with no writer anywhere in the app, so a shop
   * whose preferred currency was USD or EUR had every document written to the ledger as lira, while
   * the summary screen printed those same figures with a dollar sign. The value has to come from
   * {@link LookupData.preferredCurrency}, which is the one place that knows it.</p>
   *
   * <p>Read-only rather than writable: nothing at the counter changes a document's currency halfway
   * through a basket, and every price already typed would mean something else if it could. If a
   * per-fiş picker is ever wanted, it belongs on a `linkedSignal` over this source — not on a default
   * that silently stands in for the answer.</p>
   */
  readonly currency: Signal<DisplayCurrency>;

  constructor(currency: Signal<DisplayCurrency>) {
    this.currency = currency;
  }

  readonly items = signal<DraftItem[]>([]);
  readonly tenders = signal<DraftTender[]>([]);

  readonly itemsTotal = computed(() => sum(this.items().map(lineTotal)));
  readonly tendersTotal = computed(() => sum(this.tenders().map(lineTotal)));

  /** Positive: the customer owes. Negative: the shop owes. Mirrors `SaleTotals`. */
  readonly currentAccountAmount = computed(() => round(this.itemsTotal() - this.tendersTotal()));

  readonly isSettled = computed(() => this.currentAccountAmount() === 0);

  readonly isEmpty = computed(() => this.items().length === 0 && this.tenders().length === 0);

  /**
   * Whether the basket may be completed.
   *
   * Mirrors the two refusals the backend would give, so the seller is stopped by a disabled button
   * rather than by a red toast after the tap: a document needs a drawer and something on it, and one
   * that does not settle needs a customer.
   */
  readonly canComplete = computed(
    () =>
      this.vaultId() !== null &&
      !this.isEmpty() &&
      (this.isSettled() || this.customerId() !== null),
  );

  addItem(item: DraftItem): void {
    this.items.update((lines) => [...lines, item]);
  }

  addTender(tender: DraftTender): void {
    this.tenders.update((lines) => [...lines, tender]);
  }

  removeItem(index: number): void {
    this.items.update((lines) => lines.filter((_, i) => i !== index));
  }

  removeTender(index: number): void {
    this.tenders.update((lines) => lines.filter((_, i) => i !== index));
  }

  /** True when this exact product is already in the basket — one row is one physical piece. */
  hasProduct(productId: number): boolean {
    return this.items().some((line) => line.productId === productId);
  }

  /** Clears everything but the drawer, which the seller keeps working out of. */
  reset(): void {
    this.customerId.set(null);
    this.customerName.set(null);
    this.currentAccountUnit.set(null);
    this.notes.set('');
    this.items.set([]);
    this.tenders.set([]);
  }
}

/**
 * The valuable a sell-side row is made of, or null for barcoded stock.
 *
 * <p>Null is not a missing answer here: a scanned product is one physical piece out of the case, not
 * a quantity of a substance, which is exactly why {@link lineTotal} ignores its quantity. Callers
 * that name a row have to say what they print for it, and this makes them.</p>
 */
export function itemAsset(line: DraftItem): ValuableRef | null {
  return line.kind === null
    ? null
    : {
        kind: line.kind,
        currency: line.currency,
        purity: line.purity,
        goldCoinId: line.goldCoinId,
      };
}

/**
 * The substance a tender row is made of — a card slip and a wire are both money, which is what
 * {@link tenderValuableKind} is for.
 */
export function tenderAsset(line: DraftTender): ValuableRef {
  return {
    kind: tenderValuableKind(line.tenderKind),
    currency: line.currency,
    purity: line.purity,
    goldCoinId: line.goldCoinId,
  };
}

/**
 * A product line is one piece; everything else multiplies out. Mirrors the backend exactly.
 *
 * Exported because the counter screen prints this per row and had its own copy — the same rounding
 * written twice, both claiming to mirror the backend, which is two places for one rule to drift from.
 */
export function lineTotal(line: {
  productId?: number | null;
  quantity: number;
  unitPrice: number;
}): number {
  return round(line.productId != null ? line.unitPrice : line.unitPrice * line.quantity);
}

/**
 * What a line comes to while it is still being typed — zero until both halves are there.
 *
 * Shares {@link round} with the basket totals on purpose: a dialog that rounded differently would
 * show one number and add another, and the two are read within a second of each other.
 */
export function lineTotalOf(quantity: number | null, unitPrice: number | null): number {
  return quantity !== null && unitPrice !== null ? round(quantity * unitPrice) : 0;
}

function sum(values: number[]): number {
  return round(values.reduce((total, value) => total + value, 0));
}

/**
 * Moves the decimal point by `places`, through the number's own decimal spelling.
 *
 * <p><b>Not `value * 10 ** places`.</b> That multiplication is where binary floating point loses
 * the boundary: `2.345 * 100` is `234.49999999999997`, so `Math.round` sees a number just under the
 * half and rounds down, while the backend's `decimal` sees exactly `234.5` and rounds up. Going via
 * `toString()` asks JavaScript for the shortest decimal that round-trips — "2.345" — and re-parses
 * "2.345e2", which lands on exactly 234.5. That is the same figure C#'s `decimal` is working with,
 * which is the whole point.</p>
 *
 * <p>The exponent is folded rather than appended: a value already in exponential form stringifies as
 * `"1e-7"`, and `"1e-7e2"` parses to `NaN`.</p>
 */
function shiftPoint(value: number, places: number): number {
  const [mantissa, exponent = '0'] = value.toString().split('e');

  return Number(`${mantissa}e${Number(exponent) + places}`);
}

/**
 * `decimals` places, halves away from zero — the same rule `Math.Round(…, MidpointRounding.AwayFromZero)`
 * applies on the backend.
 *
 * <p>`Math.round` alone rounds halves toward +∞, which agrees with away-from-zero on positives and
 * disagrees on every negative one: it turns −2.345 into −2.34 where the backend gives −2.35. The
 * basket is full of negatives — `currentAccountAmount` is negative on every purchase fiş, which is
 * the whole hurda side of the counter — so the sign is folded out first and back in after.</p>
 */
function roundHalfAwayFromZero(value: number, decimals: number): number {
  if (!Number.isFinite(value)) return value;

  const shifted = shiftPoint(value, decimals);
  const rounded = shifted < 0 ? -Math.round(-shifted) : Math.round(shifted);

  return shiftPoint(rounded, -decimals);
}

/**
 * Two decimals, away from zero — the same rule the backend rounds by.
 *
 * Without it a basket of three lines drifts by a kuruş against the fiş it produces, and the seller
 * watches "kalan 0,01" refuse to close a sale that is paid in full.
 *
 * <p>This used to be `Math.round((value + Number.EPSILON) * 100) / 100`, which mirrored the backend
 * on neither half of its claim. `Number.EPSILON` is 2.2e-16 — below the gap between adjacent doubles
 * for any value above about 1 — so adding it to a price changes nothing at all, and the multiply it
 * was meant to protect still lost the boundary. And `Math.round` rounds negatives the wrong way
 * outright. A purchase fiş residual of −2,345 read −2,34 under the seller's thumb and was written as
 * −2,35 by the fiş.</p>
 *
 * Exported for {@link ./vault-stock}, which subtracts basket quantities from drawer balances and
 * needs the identical rule: every quantity the backend stores is `(18,2)` or `(9,2)`, so a remainder
 * left at 7.100000000000001 would refuse a line for 7,10 that the drawer can cover exactly.
 */
export function round(value: number): number {
  return roundHalfAwayFromZero(value, 2);
}

/**
 * Money converted to grams of fine metal, rounded the way the ledger stores it.
 *
 * <p>Mirrors `ValuationMath.FineGramsOf` — three decimals, away from zero. This is the number the
 * seller says out loud before tapping "fişi tamamla" ("kalan 4,58 gram"), and the backend writes its
 * own figure from the same money and the same rate. A raw division here rounds differently at the
 * third decimal, so the preview and the fiş disagree about a debt the customer just agreed to.</p>
 *
 * <p>Signed, exactly as `FineGramsOf` is: a residual the shop owes stays negative through the
 * conversion. That is the direction {@link round} used to get wrong — see its note.</p>
 *
 * <p>Beside {@link round} because it is the same kind of rule: mirror the backend's arithmetic
 * exactly, in the one place that is allowed to know it.</p>
 */
export function fineGramsOf(money: number, gramRate: number): number {
  return roundHalfAwayFromZero(money / gramRate, 3);
}

/** The buttons the tender basket offers, in the order the jeweler listed them on the call. */
export const TENDER_ORDER: readonly TenderKind[] = [
  'ScrapGold',
  'GoldCoin',
  'GoldBar',
  'CreditCard',
  'BankTransfer',
  'Cash',
  'ScrapSilver',
  'SilverBar',
] as const;

/**
 * The two tenders that are not a substance: money arriving down a wire rather than over the counter.
 *
 * They are the whole difference between the two baskets — a till sells gold, silver and notes, but
 * it does not sell a card payment. Everything else falls through to the icon its own metal already
 * has, so the same drawer of gold cannot show one icon on one basket and another on the other.
 */
const PAYMENT_RAILS: Partial<Record<TenderKind, string>> = {
  CreditCard: 'pi-credit-card',
  BankTransfer: 'pi-building-columns',
};

export function isPaymentRail(kind: TenderKind): boolean {
  return kind in PAYMENT_RAILS;
}

export function tenderIcon(kind: TenderKind): string {
  return PAYMENT_RAILS[kind] ?? kindIcon(tenderValuableKind(kind));
}

/**
 * The tones the payment rails get, on the same reasoning as {@link PAYMENT_RAILS} above.
 *
 * <p>Falling through to `Cash`'s green — which is what {@link tenderValuableKind} would have made
 * them do — would have painted the three money buttons one colour, and they sit next to each other.
 * A rail is money, but it is not the till.</p>
 */
const PAYMENT_RAIL_TONES: Partial<Record<TenderKind, string>> = {
  CreditCard: 'text-tender-card',
  BankTransfer: 'text-tender-transfer',
};

/**
 * The tone that goes with {@link tenderIcon} — see {@link kindTone}.
 *
 * <p>Substances fall through to the tone their own metal already has, exactly as their icon does, so
 * one drawer of gold cannot read gold on one basket and something else on the other.</p>
 */
export function tenderTone(kind: TenderKind): string {
  return PAYMENT_RAIL_TONES[kind] ?? kindTone(tenderValuableKind(kind));
}

/**
 * What a counter calls a substance on a button — "Hurda", "Sarrafiye", "Gram Altın".
 *
 * <p>Both baskets read it, so the same thing cannot be called two names depending on which side of
 * the counter it is on. It is deliberately not `valuable.kind.*`: that is the longer form a drawer
 * row needs to tell hurda altın from hurda gümüş, and it does not fit a 105 px button.</p>
 *
 * <p>One key set serves both because every {@link ValuableKind} is spelled exactly like its
 * {@link TenderKind} — `tenderValuableKind` is the identity on all five substances.</p>
 */
export function kindLabelKey(kind: ValuableKind | TenderKind): string {
  return `sale.tenderKind.${kind}`;
}

/**
 * The substance a tender is made of. Mirrors `TenderKindExtensions.ToValuableKind`.
 *
 * <p><b>A total record, deliberately not a switch with a default.</b> It was one, and adding
 * `SilverBar` to the enum silently mapped it to cash — the tender dialog would have asked which
 * currency a silver ingot was in and booked the line as banknotes. Nothing failed to compile and
 * nothing failed at runtime; the money would simply have landed in the wrong drawer. Written this
 * way, the next kind added to `TenderKind` cannot build until someone says what it is made of.</p>
 */
const TENDER_SUBSTANCE: Record<TenderKind, ValuableKind> = {
  ScrapGold: 'ScrapGold',
  GoldCoin: 'GoldCoin',
  GoldBar: 'GoldBar',
  ScrapSilver: 'ScrapSilver',
  SilverBar: 'SilverBar',
  Cash: 'Cash',
  CreditCard: 'Cash',
  BankTransfer: 'Cash',
};

export function tenderValuableKind(kind: TenderKind): ValuableKind {
  return TENDER_SUBSTANCE[kind];
}

/** True for the one tender that is split over months. */
export function allowsInstalments(kind: TenderKind): boolean {
  return kind === 'CreditCard';
}

/** True for the one tender that has to say which account it landed in. */
export function requiresBankAccount(kind: TenderKind): boolean {
  return kind === 'BankTransfer';
}
