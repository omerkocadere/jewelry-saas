import type {
  DisplayCurrency,
  SaleDocumentDto,
  SaleItemDto,
  SaleTenderDto,
  ValuableRefDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { isPricedAtPar, ValuableNamer } from '@shared/valuables/valuable';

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
  readonly unit: { readonly quantity: string; readonly price: number } | null;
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
  /** What the row earned, in grams of fine gold. Null for a caller who may not see it. */
  readonly profit: number | null;
}

/** What a fiş row needs from its screen before it can be drawn. */
export interface MovementRowContext {
  /** The document's own money: what a rate is measured against, and what every total is printed in. */
  readonly currency: DisplayCurrency;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * Both baskets, folded into the one list the counter reads back.
 *
 * <p>Items first, then tenders — the order the fiş was filled and the order the conversation went in:
 * what the customer took, then what they handed over. Not sorted by time, because lines carry none of
 * their own; the document's own order is the only order there is.</p>
 */
export function toMovementRows(sale: SaleDocumentDto, context: MovementRowContext): MovementRow[] {
  return [
    ...sale.items.map((item) => itemRow(item, sale.currency, context)),
    ...sale.tenders.map((tender) => tenderRow(tender, sale.currency, context)),
  ];
}

function itemRow(
  item: SaleItemDto,
  currency: DisplayCurrency,
  context: MovementRowContext,
): MovementRow {
  const isProduct = item.productId !== null && item.productId !== undefined;

  return {
    id: `i${item.id}`,
    code: itemCode(item.asset ?? null, isProduct),
    direction: 'out',
    // A product carries no valuable; its snapshot columns name it instead.
    label: item.asset
      ? context.namer.label(item.asset)
      : item.productName
        ? `${item.productCode} · ${item.productName}`
        : (item.productCode ?? ''),
    sublabel: null,
    amount: item.lineTotal,
    // A Product row is one physical piece — its quantity is fixed at 1, so the × would only repeat
    // the amount beside it.
    unit: isProduct
      ? null
      : unitOf(item.asset ?? null, item.quantity, item.unitPrice, currency, context),
    pureGold: item.pureGoldGrams > 0 ? item.pureGoldGrams : null,
    notes: [],
    // A sell-side line has no bank between it and the money — all three are card facts.
    netAmount: null,
    chargedAmount: null,
    customerCommissionRate: null,
    standardAmount: null,
    profit: item.profitPureGoldGrams ?? null,
  };
}

function tenderRow(
  tender: SaleTenderDto,
  currency: DisplayCurrency,
  context: MovementRowContext,
): MovementRow {
  return {
    id: `t${tender.id}`,
    code: tenderCode(tender),
    direction: 'in',
    // Two axes, both printed: the instrument the seller pressed, then what it is made of.
    label: context.t(`sale.tenderKind.${tender.tenderKind}`),
    sublabel: context.namer.label(tender.asset),
    amount: tender.lineAmount,
    unit: unitOf(tender.asset, tender.quantity, tender.unitPrice, currency, context),
    pureGold: tender.pureGoldGrams > 0 ? tender.pureGoldGrams : null,
    notes: [
      ...(tender.instalments && tender.instalments > 1
        ? [`${tender.instalments} ${context.t('sale.instalmentsShort')}`]
        : []),
      ...(tender.bankAccountName ? [tender.bankAccountName] : []),
    ],
    // Each only when it differs from the line: on any other tender they would be the same number
    // printed two and three times.
    netAmount: tender.netAmount !== tender.lineAmount ? tender.netAmount : null,
    // Gated on the instrument, not only on the figures. "Karta çekilecek" is a card fact, and a cash
    // row is never the place to print one whatever the column happens to hold.
    chargedAmount:
      tender.tenderKind === 'CreditCard' && tender.chargedAmount !== tender.lineAmount
        ? tender.chargedAmount
        : null,
    customerCommissionRate:
      tender.commissionBearer === 'Customer' ? (tender.commissionRate ?? null) : null,
    // Only when the counter agreed something other than the book value. Equal figures printed twice
    // say nothing, and cash in the shop's own money is always equal.
    standardAmount:
      tender.standardAmount !== null &&
      tender.standardAmount !== undefined &&
      tender.standardAmount !== tender.lineAmount
        ? tender.standardAmount
        : null,
    profit: tender.profitPureGoldGrams ?? null,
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
    case 'ScrapSilver':
      return 'scrapOut';
    default:
      return 'cashOut';
  }
}

/** What arrived, by the instrument the seller pressed — the axis the customer's copy reads by. */
function tenderCode(tender: SaleTenderDto): MovementCode {
  switch (tender.tenderKind) {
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
    case 'ScrapSilver':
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
): { quantity: string; price: number } | null {
  // The shared rule, not a second spelling of it: `pos-screen.rateOf` asks the same question about
  // the same rows, and a lira that is "at par" on the basket but not on the receipt is the one
  // disagreement this fiş must never show.
  if (asset === null || isPricedAtPar(asset.kind, asset.currency, currency)) return null;

  return { quantity: context.namer.quantity(asset, quantity), price };
}
