import type { DisplayCurrency, LegDto, SaleDocumentDto, ValuableRefDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { isPricedAtPar, quantitySuffixKey, ValuableNamer } from '@shared/valuables/valuable';

/**
 * Which way a line moved. Carried as data because it is the one thing the merged list must not lose.
 *
 * <p>The two baskets used to say this by sitting apart. A single chronological list is what the
 * counter actually reads back — "yüzük çıktı, nakit girdi, hurda girdi" — but only because every row
 * still states its direction, in the code, in the sign and in the arrow. Drop any of those and the
 * fiş stops explaining itself.</p>
 */
export type MovementDirection = 'out' | 'in';

/**
 * The two-letter code a jeweler reads a fiş by — AS, NG, HG.
 *
 * <p><b>Derived, never stored.</b> It is a display convention over facts the document already holds:
 * whether the row is an item or a tender, and what it is made of. Putting it in the domain would
 * invent a third taxonomy beside `VaultMovementType` and `TenderKind`, and the three would drift.</p>
 *
 * <p>The letters themselves live in the i18n catalog: they are Turkish abbreviations (Altın Satış,
 * Nakit Giriş, Hurda Giriş) and an English fiş wants different ones.</p>
 */
export type MovementCode =
  | 'productOut'
  | 'coinOut'
  | 'barOut'
  | 'scrapOut'
  | 'cashOut'
  | 'cashIn'
  | 'cardIn'
  | 'transferIn'
  | 'coinIn'
  | 'barIn'
  | 'scrapIn';

/** One movement on the fiş, with every decision already made. The template renders and decides nothing. */
export interface MovementRow {
  /** Unique across both sources — item 12 and tender 12 are different rows. */
  readonly id: string;
  readonly code: MovementCode;
  readonly direction: MovementDirection;
  readonly label: string;
  /** The substance under a tender's instrument — "Kart · Türk Lirası". Null on an item row. */
  readonly sublabel: string | null;
  readonly amount: number;
  /**
   * `quantity × price`, or null when that multiplication only repeats the amount.
   *
   * <p>The quantity arrives already written out — "2,60 gr", "2 adet", "$100,00" — because how much
   * of a thing there is depends on what the thing is, and {@link ValuableNamer.quantity} is where
   * that rule lives. A raw decimal pipe here printed a 2,60 gram hurda as "2,6".</p>
   */
  readonly unit: {
    readonly quantity: string;
    readonly price: number;
    /** What the price is per — "/gr", "/adet", or empty. See {@link unitOf}. */
    readonly per: string;
  } | null;
  /** Fine gold on the line, in grams; null when the line carries none. */
  readonly pureGold: number | null;
  /** Taksit and bank name — plain text, printed under the unit price. */
  readonly notes: readonly string[];
  /** What the shop keeps after a commission it bore; null when it equals the line amount. */
  readonly netAmount: number | null;
  /**
   * What the terminal was charged, printed only when it is not the line.
   *
   * <p>The customer's copy has to state it: on a customer-borne card the slip was larger than the
   * goods, and until this existed the fiş said ₺1.000 while their statement said ₺1.025,64 with
   * nothing on either document explaining the gap.</p>
   */
  readonly chargedAmount: number | null;
  /**
   * The rate, and only where the customer paid it.
   *
   * <p>A commission the <b>shop</b> bore is the shop's cost of taking a card. It is on the fiş as a
   * net figure for the shop's own copy, but the percentage behind it is nobody else's business and
   * printing it on a customer's receipt volunteers the shop's banking terms.</p>
   */
  readonly customerCommissionRate: number | null;
  /**
   * What the shop's own rules said this tender was worth, printed only when the counter agreed
   * something else — "standart alış 10.374,00 ₺" beside a line taken at 10.000.
   */
  readonly standardAmount: number | null;
  /**
   * What the row was worth in the fiş's own metal — the has that crossed on it.
   *
   * <p>Not what the row earned: a fiş's profit belongs to the whole document, the has in less the has
   * out, and no single line owns a share of it. Null when nothing could value the line, on a
   * fixed-cost fiş, and for a reader the server withheld it from.</p>
   */
  readonly fineValue: number | null;
}

/** What a fiş row needs from its screen before it can be drawn. */
export interface MovementRowContext {
  /** The document's own money: what a rate is measured against, and what every total is printed in. */
  readonly currency: DisplayCurrency;
  readonly locale: string;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * One side of the fiş, in the document's own order.
 *
 * <p><b>The two sides are read apart, not folded together.</b> What left the shop — pieces off the
 * shelf and valuables off the drawer — and what arrived — the tenders — are the two columns a
 * jeweler reads a fiş by. What is left on the account is neither, and the screen states it once,
 * under both.</p>
 *
 * <p>Not sorted by time — legs carry none of their own; the document's order is the only order
 * there is.</p>
 */
export function toMovementRows(
  sale: SaleDocumentDto,
  side: MovementDirection,
  context: MovementRowContext,
): MovementRow[] {
  return side === 'out'
    ? sale.legs
        .filter((leg) => leg.kind === 'Product' || leg.kind === 'DrawerItem')
        .map((leg) => itemRow(leg, sale.currency, context))
    : sale.legs
        .filter((leg) => leg.kind === 'Tender')
        .map((leg) => tenderRow(leg, sale.currency, context));
}

function itemRow(leg: LegDto, currency: DisplayCurrency, context: MovementRowContext): MovementRow {
  const isProduct = leg.kind === 'Product';

  return {
    id: leg.id,
    code: itemCode(leg.asset, isProduct),
    direction: 'out',
    // A product carries no valuable; its snapshot columns name it instead.
    label: leg.asset
      ? context.namer.label(leg.asset)
      : leg.productName
        ? `${leg.productCode} · ${leg.productName}`
        : (leg.productCode ?? ''),
    sublabel: null,
    amount: leg.amount ?? 0,
    // A Product row is one physical piece — its quantity is fixed at 1, so the × would only repeat
    // the amount beside it.
    unit: isProduct ? null : unitOf(leg.asset, leg.quantity, leg.unitPrice ?? 0, currency, context),
    pureGold: leg.pureGoldGrams > 0 ? leg.pureGoldGrams : null,
    notes: [],
    // A sell-side line has no bank between it and the money — all three are card facts.
    netAmount: null,
    chargedAmount: null,
    customerCommissionRate: null,
    standardAmount: null,
    fineValue: leg.fineValue,
  };
}

function tenderRow(leg: LegDto, currency: DisplayCurrency, context: MovementRowContext): MovementRow {
  const card = leg.card;
  const amount = leg.amount ?? 0;
  const atABank = leg.tenderKind === 'CreditCard' || leg.tenderKind === 'BankTransfer';

  return {
    id: leg.id,
    code: tenderCode(leg),
    direction: 'in',
    // Two axes, both printed: the instrument the seller pressed, then what it is made of.
    label: context.t(`sale.tenderKind.${leg.tenderKind}`),
    sublabel: leg.asset ? context.namer.label(leg.asset) : null,
    amount,
    unit: unitOf(leg.asset, leg.quantity, leg.unitPrice ?? 0, currency, context),
    pureGold: leg.pureGoldGrams > 0 ? leg.pureGoldGrams : null,
    notes: [
      ...(card && card.instalments > 1 ? [`${card.instalments} ${context.t('sale.instalmentsShort')}`] : []),
      // The account a card or a havale landed in. Cash lands in the fiş's own drawer, which the page
      // already names.
      ...(atABank && leg.vaultName ? [leg.vaultName] : []),
    ],
    // Each only when it differs from the line: on any other tender they would be the same number
    // printed two and three times.
    netAmount: card && card.net !== amount ? card.net : null,
    // "Karta çekilecek" is a card fact, and only a card carries one.
    chargedAmount: card && card.charged !== amount ? card.charged : null,
    customerCommissionRate: card?.bearer === 'Customer' ? card.commissionRate : null,
    // Only when the counter agreed something other than the book value. Equal figures printed twice
    // say nothing, and cash in the shop's own money is always equal.
    standardAmount:
      leg.standardAmount !== null && leg.standardAmount !== amount ? leg.standardAmount : null,
    fineValue: leg.fineValue,
  };
}

/**
 * What left the shop, by what it was made of.
 *
 * <p>Cash leaving is a <i>çıkış</i>, not a sale: it is the change or the payout on a fiş the shop is
 * buying on, and calling it a sale would put a purchase in the day's sales figures.</p>
 */
function itemCode(asset: ValuableRefDto | null, isProduct: boolean): MovementCode {
  if (isProduct || asset === null) return 'productOut';

  switch (asset.kind) {
    case 'GoldCoin':
      return 'coinOut';
    case 'GoldBar':
    case 'SilverBar':
      return 'barOut';
    case 'ScrapGold':
      return 'scrapOut';
    default:
      return 'cashOut';
  }
}

/** What arrived, by the instrument the seller pressed — the axis the customer's copy reads by. */
function tenderCode(leg: LegDto): MovementCode {
  switch (leg.tenderKind) {
    case 'CreditCard':
      return 'cardIn';
    case 'BankTransfer':
      return 'transferIn';
    case 'GoldCoin':
      return 'coinIn';
    case 'GoldBar':
    case 'SilverBar':
      return 'barIn';
    case 'ScrapGold':
      return 'scrapIn';
    default:
      return 'cashIn';
  }
}

/**
 * `quantity × price`, or null when that multiplication says nothing the amount does not.
 *
 * <p><b>Money in the document's own currency has no rate against itself.</b> The field could only
 * ever read 1,00 — the POS dialog hides it for exactly that reason, and a fiş that printed it would
 * disagree with the screen that produced it. Foreign cash keeps it: "doları 41'den aldım" is the
 * entire content of that line.</p>
 */
function unitOf(
  asset: ValuableRefDto | null,
  quantity: number,
  price: number,
  currency: DisplayCurrency,
  context: MovementRowContext,
): { quantity: string; price: number; per: string } | null {
  // The shared rule, not a second spelling of it: `pos-screen.rateOf` asks the same question about
  // the same rows, and a lira that is "at par" on the basket but not on the receipt is the one
  // disagreement this fiş must never show.
  if (asset === null || isPricedAtPar(asset.kind, asset.currency, currency)) return null;

  // "10,00 gr × ₺6.000,00" was read as the day's gold price — a jeweler seeing a bare figure beside a
  // weight assumes the has rate, and on this fiş the two were ₺6.000 and ₺7.000. The denominator says
  // which it is: what the seller agreed per gram on the scale, not per gram of has.
  const per = quantitySuffixKey(asset.kind);

  return {
    quantity: context.namer.quantity(asset, quantity),
    price,
    per: per === null ? '' : `/${context.t(per)}`,
  };
}
