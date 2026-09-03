import type {
  DisplayCurrency,
  SaleDocumentDto,
  SaleItemDto,
  SaleTenderDto,
  ValuableRefDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { formatFineGrams } from '@shared/money';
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
  /** Where that figure came from, already worded and formatted. Empty when nothing can be shown. */
  readonly basis: readonly MovementBasis[];
  /**
   * What the ladder above means, when part of it is money the fiş deliberately does not book.
   *
   * <p>Its own field rather than a rung's aside: a shop that buys 14K at 570 milyem receives metal at
   * 585, and that spread belongs to the gap between two rungs, not to either of them. Hung off a rung
   * it printed between the figures and broke the one thing the ladder is for — three numbers on one
   * scale, read down.</p>
   */
  readonly basisNote: MovementNote | null;
}

/**
 * A sentence under the ladder, and how loudly to say it.
 *
 * <p>The tone is decided here because the two cases are not the same statement. A shop buying under
 * its hallmark is holding metal back for the refinery, which is ordinary and grey. A shop whose book
 * value sits <i>above</i> the metal has written down gold that never arrived, and the earnings figure
 * on the same row is high by exactly that much — nothing else on the fiş says so.</p>
 */
export interface MovementNote {
  readonly text: string;
  readonly tone: 'neutral' | 'warn';
}

/**
 * One rung of "where this row's earnings came from".
 *
 * <p>Worded and formatted here rather than in the template, for the same reason every other decision
 * on a row is: the arithmetic behind a jeweler's profit is the part that has to be right, and a
 * template that assembles it is a template nobody can test.</p>
 */
export interface MovementBasis {
  readonly label: string;
  readonly value: string;
  /**
   * The i18n key behind the rung's "?", or <c>null</c> for a rung that needs no explaining.
   *
   * <p>On the rung rather than on the ladder: the three figures are different questions — what a
   * piece cost, what its metal really holds, what was handed over — and one popover over the
   * heading would have to answer all of them at once, which is how a jeweler ends up reading none
   * of it.</p>
   */
  readonly help: string | null;
}

/** What a fiş row needs from its screen before it can be drawn. */
export interface MovementRowContext {
  /** The document's own money: what a rate is measured against, and what every total is printed in. */
  readonly currency: DisplayCurrency;
  /** The fiş's sealed has gram rate, or null when it was written without one. No rate, no basis. */
  readonly pureGoldRate: number | null;
  readonly locale: string;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * One side of the fiş, in the document's own order.
 *
 * <p><b>The two sides are read apart, not folded together.</b> They were briefly one list, on the
 * reasoning that a fiş's two sources of profit are easier to add up in one column — but the document
 * itself keeps them apart (<c>ItemProfitPureGold</c> and <c>TenderProfitPureGold</c> are separate
 * columns), and a screen that flattens a distinction its own data holds makes the reader rebuild it.
 * Each side now carries its own money and its own earnings, which is the pair the shop actually
 * reasons with: what selling made, and what buying made.</p>
 *
 * <p>Not sorted by time — lines carry none of their own; the document's order is the only order
 * there is.</p>
 */
export function toMovementRows(
  sale: SaleDocumentDto,
  side: MovementDirection,
  context: MovementRowContext,
): MovementRow[] {
  return side === 'out'
    ? sale.items.map((item) => itemRow(item, sale.currency, context))
    : sale.tenders.map((tender) => tenderRow(tender, sale.currency, context));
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
    basis: itemBasis(item, context),
    basisNote: null,
  };
}

/**
 * How a sold line's earnings were arrived at, on one scale: what it cost, what its label asked, and
 * what it fetched. The profit printed beside the row is the third less the first.
 *
 * <p>Empty when the line was never costed — a piece with no workmanship on file, or a fiş written
 * while the rate feed was down. Nothing is invented to fill the gap; the row simply does not explain
 * itself, and the document says why elsewhere.</p>
 */
function itemBasis(item: SaleItemDto, context: MovementRowContext): MovementBasis[] {
  const { costPureGoldGrams: cost, realizedPureGoldGrams: realized } = item;
  if (cost === null || cost === undefined || realized === null || realized === undefined) return [];

  const has = (value: number) =>
    `${formatFineGrams(value, context.locale)} ${context.t('sale.hasShort')}`;

  return [
    { label: context.t('sale.basis.cost'), value: has(cost), help: 'sale.help.basisCost' },
    // The target is the label's ambition, not a step in the subtraction — it sits between the two so
    // the reader can see at a glance which side of it the sale landed on.
    ...(item.targetPureGoldGrams !== null && item.targetPureGoldGrams !== undefined
      ? [
          {
            label: context.t('sale.basis.target'),
            value: has(item.targetPureGoldGrams),
            help: 'sale.help.basisTarget',
          },
        ]
      : []),
    {
      label: context.t('sale.basis.realized'),
      value: has(realized),
      help: 'sale.help.basisRealized',
    },
  ];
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
    basis: tenderBasis(tender, currency, context),
    basisNote: milyemNote(tender, currency, context),
  };
}

/**
 * How a receipt's earnings were arrived at — and, for metal, what the fiş deliberately left out.
 *
 * <p>Three figures on one scale, which is the only way the two gains on a hurda line can be told
 * apart: the fine gold actually in the metal, what the shop's own milyem says that metal is worth,
 * and what the shop paid. The middle rung is the one the profit column measures against.</p>
 *
 * <pre>
 *   1,521  metal in the scrap        ─┐
 *   1,482  the shop's own book value ─┬─ 1,521 − 1,482 = 0,039  milyem, still metal in the drawer
 *   1,429  what was paid             ─┘   1,482 − 1,429 = 0,053  negotiation, booked as profit
 * </pre>
 *
 * <p>Empty for money in the document's own currency: its standard is its face, there is no ladder,
 * and printing one would invent a comparison nobody made.</p>
 */
/**
 * The gap between the metal a line carries and the book value the fiş priced it at, said in words.
 *
 * <p>Null unless there is one: only metal has a fine content to differ from its book value, and a
 * shop buying at exactly the hallmark has no gap at all.</p>
 *
 * <p><b>Both directions, and they are opposite statements.</b> Buying under the hallmark leaves a
 * milyem payı — real metal in the drawer the fiş declines to book, because the refinery will take it
 * back at the melt. Buying <i>over</i> the hallmark is the mirror: the shop booked more gold than the
 * scale handed it, and since earnings are <c>book − paid</c>, the green figure on that same row is
 * high by the whole difference. Nothing forbids it — a shop may buy above the hallmark to win a
 * customer, and <c>SaveValuationSettingsCommandValidator</c> says so on purpose — so the only thing
 * left to do is not print it silently.</p>
 *
 * <p>Two keys rather than one signed number: a template reading <c>+{{amount}}</c> rendered the
 * deficit as the literal string <c>+-0,110</c>, and its sentence ("stays in the drawer as metal")
 * was false in the very case worth reading.</p>
 */
function milyemNote(
  tender: SaleTenderDto,
  currency: DisplayCurrency,
  context: MovementRowContext,
): MovementNote | null {
  const rate = context.pureGoldRate;

  if (rate === null || rate <= 0 || tender.pureGoldGrams <= 0) return null;
  if (tender.standardAmount === null || tender.standardAmount === undefined) return null;
  if (isPricedAtPar(tender.asset.kind, tender.asset.currency, currency)) return null;

  const book = Math.round((tender.standardAmount / rate) * 1000) / 1000;
  const spread = Math.round((tender.pureGoldGrams - book) * 1000) / 1000;

  if (spread === 0) return null;

  // Formatted from the magnitude either way: each sentence carries its own direction in words, so a
  // minus sign inside one would be the second place the direction is stated and the first to disagree.
  const amount = formatFineGrams(Math.abs(spread), context.locale);

  return spread > 0
    ? { text: context.t('sale.basis.milyemNote', { amount }), tone: 'neutral' }
    : { text: context.t('sale.basis.milyemShort', { amount }), tone: 'warn' };
}

function tenderBasis(
  tender: SaleTenderDto,
  currency: DisplayCurrency,
  context: MovementRowContext,
): MovementBasis[] {
  const rate = context.pureGoldRate;
  const paid = tender.pureGoldValue;

  if (rate === null || rate <= 0 || paid === null || paid === undefined) return [];
  if (isPricedAtPar(tender.asset.kind, tender.asset.currency, currency)) return [];

  const has = (value: number) =>
    `${formatFineGrams(value, context.locale)} ${context.t('sale.hasShort')}`;
  const book =
    tender.standardAmount !== null && tender.standardAmount !== undefined
      ? Math.round((tender.standardAmount / rate) * 1000) / 1000
      : null;

  return [
    // Only where the thing is metal. A dollar has no fine gold in it, and a rung reading 0,000 would
    // read as a loss rather than as a category that does not apply.
    ...(tender.pureGoldGrams > 0
      ? [
          {
            label: context.t('sale.basis.metalIn'),
            value: has(tender.pureGoldGrams),
            help: 'sale.help.basisMetalIn',
          },
        ]
      : []),
    ...(book !== null
      ? [{ label: context.t('sale.basis.book'), value: has(book), help: 'sale.help.basisBook' }]
      : []),
    { label: context.t('sale.basis.paid'), value: has(paid), help: 'sale.help.basisPaid' },
  ];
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
