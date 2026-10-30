import { formatNumber } from '@angular/common';
import { computed, inject, LOCALE_ID, Service, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type {
  GoldCoinDto,
  Karat,
  SettlementUnit,
  TenderKind,
  ValuableKind,
  VaultSummaryDto,
} from '@core/api/models';
import { injectT, type TranslateFn } from '@core/i18n';
import {
  type CurrencyUnit,
  formatGrams,
  formatMoney,
  formatRate,
  isMetalUnit,
  roundAwayFromZero,
  SETTLEMENT_UNITS_VALUED_IN_HAS,
} from '@shared/money';
import { KARAT_OPTIONS } from '@shared/utils/product-helpers';
import type { InputNumberMode } from 'primeng/types/inputnumber';

/**
 * The kinds a drawer holds, in the order the sales call listed them — gold first, because it is
 * what walks in the door most.
 *
 * Mirrors `Domain/Valuables/ValuableKind.cs`. An explicit list rather than the generated enum object
 * so the order is ours rather than the compiler's.
 */
export const VALUABLE_KINDS: readonly ValuableKind[] = [
  'Gold',
  'GoldCoin',
  'GoldJewelry',
  'Cash',
  'SilverBar',
] as const;

/**
 * The kinds a drawer hands over the counter — {@link VALUABLE_KINDS} less unbarcoded jewellery.
 *
 * <p><b>Gold is on it, at one karat.</b> A tenant takes gold in at any karat and hands it out at 24 ayar
 * only — {@link GRAM_GOLD_KARAT} — so the button is the same on both sides and the giving side's tray
 * is the {@link givenShelf} of gold, gram altın: see {@link canBeHandedOut}.</p>
 *
 * <p>Gold of another karat still leaves a drawer, just never through a fiş: it goes to a refinery or
 * another branch as a withdrawal or a transfer, which is what those movement types are for. Nothing is
 * trapped by this list.</p>
 *
 * <p><b>Unbarcoded jewellery is not on it</b>, and for a different reason: it goes on no fiş at all, on
 * either side (`ValuableKindExtensions.IsOnTheCounter`, which the server enforces). It arrives on a
 * stock purchase and leaves as each piece is labelled; the drawer dialogs still move, transfer and
 * count it.</p>
 */
export const GIVEN_VALUABLE_KINDS: readonly ValuableKind[] = VALUABLE_KINDS.filter(
  (kind) => kind !== 'GoldJewelry',
);

/**
 * The karats gold may be held at. Mirrors `KaratFineness.GoldKarats`.
 *
 * <p>Derived from {@link KARAT_OPTIONS} rather than restated: that list is the app's one hallmark
 * table, and `product-helpers.spec.ts` already asserts no `Karat` enum member is missing from it.
 * Written out again here, a karat added to the enum would keep working on every product screen and
 * silently vanish from the drawer and POS pickers — the one place with no guard to catch it.</p>
 */
export const GOLD_KARATS: readonly Karat[] = KARAT_OPTIONS.filter(
  (k) => k.metalType === 'Gold',
).map((k) => k.value);

/**
 * The one karat gold is handed out at: gram altın. Mirrors `KaratFineness.GramGoldKarat`.
 *
 * <p>The counter takes gold in at any karat and gives it out at this one — 22 ayar and 14 ayar leave as
 * finished pieces, which are barcoded stock. The server refuses any other karat on a giving line
 * (`Valuable.OnlyGramGoldIsHandedOut`); this is the same rule, so the screen never offers the line.</p>
 */
export const GRAM_GOLD_KARAT: Karat = '24K';

/**
 * Every gold hallmark below gram altın's — gold alloyed with another metal. Mirrors
 * `KaratFineness.AlloyedGoldKarats`.
 *
 * <p>Two things are made of it and nothing else is: the hurda a customer brings, and the finished
 * jewellery a supplier delivers. 24 ayar is neither — gold at that hallmark is gram altın, and there is
 * no 24-ayar piece of jewellery to label out of a delivery.</p>
 */
export const ALLOYED_GOLD_KARATS: readonly Karat[] = GOLD_KARATS.filter(
  (karat) => karat !== GRAM_GOLD_KARAT,
);

/**
 * The one hallmark a silver bar exists at. Mirrors `KaratFineness.SilverBarKarats` — the provider
 * quotes a single silver instrument (`GUMUS_TL`, a gram of fine silver), so there is no 925 ingot to
 * price. Sterling reaches the counter as jewelry, which is barcoded stock and already has a home.
 */
export const SILVER_BAR_KARATS: readonly Karat[] = ['999'] as const;

/**
 * What one button opens: a {@link ValuableKind}, or one of the two halves gold splits into.
 *
 * <p><b>Gold is one kind and two shelves.</b> The data has one row per ayar, but a jeweler keeps two
 * things apart: <i>gram altın</i>, the 24 ayar the tenant sells by the gram, and <i>hurda</i>, everything
 * below it that a customer brings in. A drawer dialog shows them as two buttons, the way the tenant says
 * them. {@link ValuableKind} `'Gold'` itself stays a shelf — every karat at once — for the counter's
 * taking side, where the customer's gold may be either.</p>
 *
 * <p>Not an enum from the server on purpose: the server has one kind, and a second enum there would
 * invent a distinction the books do not make.</p>
 */
export type ValuableShelf = ValuableKind | 'GramGold' | 'Scrap';

/**
 * The shelves a drawer dialog opens its tiles from — gold's two halves in place of gold, otherwise
 * {@link VALUABLE_KINDS}.
 */
export const DRAWER_SHELVES: readonly ValuableShelf[] = [
  'GramGold',
  'Scrap',
  'GoldCoin',
  'GoldJewelry',
  'Cash',
  'SilverBar',
] as const;

/** The kind a shelf is made of. */
export function kindOfShelf(shelf: ValuableShelf): ValuableKind {
  return shelf === 'GramGold' || shelf === 'Scrap' ? 'Gold' : shelf;
}

/** The shelf a valuable is kept on. */
export function shelfOf(ref: ValuableRef): ValuableShelf {
  if (ref.kind !== 'Gold') return ref.kind;

  return ref.purity === GRAM_GOLD_KARAT ? 'GramGold' : 'Scrap';
}

/**
 * The shelf a fiş hands a kind over from — gold only as gram altın, everything else as it is. The
 * giving side's tray, picker and button all ask this rather than each knowing the rule.
 */
export function givenShelf(kind: ValuableKind): ValuableShelf {
  return kind === 'Gold' ? 'GramGold' : kind;
}

/**
 * The karats a shelf may be held at. {@link GOLD_KARATS} is the fallback: gold weighed against the
 * tenant's own milyem prices at any hallmark, which is what the whole `'Gold'` shelf is.
 */
export function purityOptionsFor(shelf: ValuableShelf): readonly Karat[] {
  switch (shelf) {
    case 'GramGold':
      return [GRAM_GOLD_KARAT];
    case 'Scrap':
    case 'GoldJewelry':
      return ALLOYED_GOLD_KARATS;
    case 'SilverBar':
      return SILVER_BAR_KARATS;
    default:
      return GOLD_KARATS;
  }
}

/**
 * Whether the counter hands this valuable over a fiş — what a giving line may be made of. Gold only at
 * {@link GRAM_GOLD_KARAT}; everything else a drawer holds, as it is. The drawer's own gate for a
 * button: gold of other karats on hand opens nothing on the giving side.
 */
export function canBeHandedOut(ref: ValuableRef): boolean {
  return ref.kind !== 'Gold' || ref.purity === GRAM_GOLD_KARAT;
}

/**
 * The karat a kind opens on: **fine metal**, which is 24K for anything gold and 999 for a silver bar.
 *
 * Gold opens at the top of its own list rather than at the hallmark that walks in most often. 22K
 * would be right more of the time and wrong invisibly — a 14K chain booked at 22K looks exactly like
 * a 14K chain booked correctly, and the fiş is the only place it ever shows. A silver bar has 999 and
 * nothing else, so its default is also its only option.
 *
 * Asked only by the counter's dialogs, for the kinds the counter trades. Unbarcoded jewellery is not
 * one of them, and must get a default of its own before it becomes one: 24K is not on that shelf's
 * list ({@link purityOptionsFor}), and a select opened on a karat it cannot show reads as empty.
 */
const DEFAULT_PURITY_BY_KIND: Partial<Record<ValuableKind, Karat>> = {
  SilverBar: '999',
};

export function defaultPurity(kind: ValuableKind): Karat {
  return DEFAULT_PURITY_BY_KIND[kind] ?? '24K';
}

/**
 * Every valuable of one kind a screen may offer, in the order a jeweler's own board lists them.
 *
 * <p>Coins come from the caller — `GoldCoinCatalog.selectableCoins`, never every coin: a coin the tenant
 * has switched off must still name an old drawer row, but offering it would book a new one nobody
 * quotes. They are sorted by the catalog's display order, which is the order the trade says them in —
 * çeyrek, yarım, tam — rather than the order their ids happen to be in.</p>
 *
 * <p>Cash is the money a drawer can value — {@link SETTLEMENT_UNITS_VALUED_IN_HAS}. A metal unit is not
 * a banknote, and sterling is not a drawer's money: nothing prices it in has, so a sterling cash line
 * would be refused wherever it was chosen, one tap after the choice.</p>
 */
export function valuablesOf(shelf: ValuableShelf, coins: readonly GoldCoinDto[]): ValuableRef[] {
  const kind = kindOfShelf(shelf);

  switch (kind) {
    case 'Cash':
      return SETTLEMENT_UNITS_VALUED_IN_HAS.map((currency) => valuableRefOf(kind, { currency }));
    case 'GoldCoin':
      return [...coins]
        .sort((a, b) => a.displayOrder - b.displayOrder)
        .map((coin) => valuableRefOf(kind, { goldCoinId: coin.id }));
    default:
      return purityOptionsFor(shelf).map((purity) => valuableRefOf(kind, { purity }));
  }
}

/**
 * Which valuable — the kind plus the one discriminator that kind needs.
 *
 * Mirrors `Domain/Valuables/ValuableRef.cs`, and is `ValuableRefDto` without `assetKey`: the
 * server computes that key from these four, so a screen building a reference out of a form holds the
 * four and never the key. Exactly one discriminator is ever set — see {@link needsCurrency},
 * {@link needsCoin} and {@link needsPurity}.
 */
export interface ValuableRef {
  kind: ValuableKind;
  currency: SettlementUnit | null;
  purity: Karat | null;
  goldCoinId: number | null;
}

/**
 * True when two references name the same valuable.
 *
 * The server's `AssetKey` by other means. Comparing the four columns rather than rebuilding that
 * string here: the key's format (`GOLD:22`, `COIN:7`) is a backend detail, and a copy of it in
 * TypeScript is a copy that can drift silently — two valuables would start comparing equal, and the
 * only place it would show is a drawer figure that is quietly wrong.
 */
export function isSameValuable(a: ValuableRef, b: ValuableRef): boolean {
  return (
    a.kind === b.kind &&
    a.currency === b.currency &&
    a.purity === b.purity &&
    a.goldCoinId === b.goldCoinId
  );
}

/**
 * How much of each valuable is on hand.
 *
 * <p>An interface rather than the drawer summary itself, so `shared/` keeps no opinion about vaults:
 * the POS counter builds one from its drawer less what the basket has already spoken for, and the
 * picker only ever asks "how many". A screen that counted something else could build one too.</p>
 */
export interface ValuableStock {
  /** On hand, in the kind's own unit — money, grams or pieces. Zero when there is none. */
  quantityOf(ref: ValuableRef): number;
}

/**
 * What a drawer's own balance says it holds, before anything on screen is counted against it.
 *
 * <p>The one reading of `VaultSummaryDto.holdings` both the counter and the drawer dialogs start from:
 * the POS takes the basket off it, a withdrawal takes its list off it.</p>
 */
export function holdingsOf(vault: VaultSummaryDto | null): ValuableStock {
  return {
    quantityOf: (ref) =>
      vault?.holdings.find((row) => isSameValuable(row.asset, ref))?.quantity ?? 0,
  };
}

/**
 * A valuable entered from the palette, and what it asks of the list it feeds.
 *
 * <p>`replace: false` adds {@link quantity} to whatever line this valuable already has — a coin tapped
 * again is one more coin. `replace: true` makes the line exactly {@link quantity} — a weight or an
 * amount is typed whole, and typing 5 g over a line of 3 g means "5 g", not "8 g".</p>
 */
export interface ValuableEntry {
  readonly ref: ValuableRef;
  readonly quantity: number;
  readonly replace: boolean;
}

/** Nothing of anything — the stock of a list nothing has been added to yet. */
export const NO_STOCK: ValuableStock = { quantityOf: () => 0 };

/**
 * How much of each valuable a list of rows holds, summed across rows and rounded the way the ledger
 * stores a quantity.
 *
 * <p><b>One reading for every list that feeds a palette</b> — the POS baskets, the drawer dialogs'
 * lines, what a basket has promised out of a drawer. Each had its own loop, and a list whose rule
 * differed by a rounding was a tile badge that disagreed with the line under it.</p>
 *
 * @param assetOf What a row is made of, or null for a row that is no valuable — a barcoded piece, a
 *   card slip — and so counts towards nothing.
 */
export function tallyOf<T extends { readonly quantity: number }>(
  lines: readonly T[],
  assetOf: (line: T) => ValuableRef | null,
): ValuableStock {
  return {
    quantityOf: (ref) =>
      roundAwayFromZero(
        lines.reduce((total, line) => {
          const asset = assetOf(line);

          return asset !== null && isSameValuable(asset, ref) ? total + line.quantity : total;
        }, 0),
        2,
      ),
  };
}

/**
 * What a line holds once a palette entry lands on it: a tap adds to the line, a typed weight or
 * amount is the line — see {@link ValuableEntry.replace}.
 */
export function enteredQuantity(current: number, entry: ValuableEntry): number {
  return entry.replace ? entry.quantity : roundAwayFromZero(current + entry.quantity, 2);
}

/** One piece more or less on a counted line — never below one; taking a line away is its cross. */
export function steppedQuantity(quantity: number, delta: 1 | -1): number {
  return Math.max(1, quantity + delta);
}

/**
 * What is left of `stock` once `taken` is counted against it — what a drawer can still give once a
 * basket or a list has spoken for part of it.
 *
 * <p>Rounded, because every quantity the backend stores is `(18,2)`: a remainder left at
 * 7.100000000000001 would refuse a line for 7,10 that the drawer covers exactly.</p>
 */
export function stockLess(stock: ValuableStock, taken: ValuableStock): ValuableStock {
  return {
    quantityOf: (ref) => roundAwayFromZero(stock.quantityOf(ref) - taken.quantityOf(ref), 2),
  };
}

/**
 * The kinds among `refs` that `stock` still holds any of — the kind grid's gate.
 *
 * <p>Deliberately coarser than the stock itself: a kind covers a whole family — every karat of scrap,
 * every minted coin — so "no 24K scrap" is emphatically not "no scrap". Only a kind with nothing left
 * in any of its valuables is closed off, which is the one case where pressing its button could open a
 * tray with no reachable tile in it. Which valuables to ask about is the caller's: the counter asks
 * its drawer's own rows, a drawer dialog the tiles a tray can offer.</p>
 */
export function kindsWithStock(
  stock: ValuableStock,
  refs: readonly ValuableRef[],
): ReadonlySet<ValuableKind> {
  return new Set(refs.filter((ref) => stock.quantityOf(ref) > 0).map((ref) => ref.kind));
}

/**
 * {@link kindsWithStock} for a drawer dialog's buttons, which are shelves: a drawer of nothing but 22
 * ayar has hurda to take out and no gram altın, so only the second button greys.
 */
export function shelvesWithStock(
  stock: ValuableStock,
  refs: readonly ValuableRef[],
): ReadonlySet<ValuableShelf> {
  return new Set(refs.filter((ref) => stock.quantityOf(ref) > 0).map(shelfOf));
}

/**
 * What one unit of each valuable is quoted at, in the money the screen is written in.
 *
 * <p>An interface for {@link ValuableStock}'s reason: `shared/` keeps no opinion about where a price
 * comes from. The POS counter answers it from its price board; the drawer dialogs price nothing and
 * pass none.</p>
 */
export interface ValuablePrices {
  /** One unit's price, or null while nothing quotes it — never zero, which would be a real price. */
  priceOf(ref: ValuableRef): number | null;
}

/**
 * The shape a kind gets, so a drawer reads at a glance on a phone.
 *
 * <p>Two of these glyphs are PrimeIcons and two are ours. The split is not arbitrary: PrimeIcons has a real
 * banknote and a real crown, so cash and jewellery use them, but it has no ingot and no minted coin —
 * the glyphs that stood in for those were a bookmark and a filled dot. The `ki-*` two are drawn in
 * PrimeIcons' own grammar so the grid reads as one set; see `src/styles/valuable-icons.css` for the
 * drawings and for why they are classes and not a component.</p>
 *
 * <p><b>Metal by weight is an ingot; the label says which metal.</b> Gold and a silver bar share a shape
 * on purpose — a shape answers "what is this", and inventing a second silhouette for silver would say
 * the two are different objects when they are the same object in a different metal. Which metal is
 * {@link kindTone}'s job, and the two functions are meant to be used together.</p>
 */
const KIND_ICONS: Record<ValuableKind, string> = {
  Cash: 'pi-money-bill',
  GoldCoin: 'ki-coin',
  Gold: 'ki-ingot',
  SilverBar: 'ki-ingot',
  // Finished goods, not metal by the gram: the one shape here that is something to wear.
  GoldJewelry: 'pi-crown',
};

export function kindIcon(kind: ValuableKind): string {
  return KIND_ICONS[kind];
}

/**
 * The colour that says which metal — the other half of {@link kindIcon}.
 *
 * <p>Because the shapes are shared per substance, this is the only thing separating "Altın"
 * from "Gümüş Külçe" in the POS grid. It is never the only thing separating them <i>on screen</i>:
 * every place that paints a tone also prints the kind's label beside it, so the colour is redundant
 * rather than load-bearing and the grid stays readable to a colour-blind seller (WCAG 1.4.1).</p>
 *
 * <p>Deliberately a separate function rather than baked into {@link kindIcon}: the movements list
 * paints its icons `text-muted-color` on purpose, and an icon string that carried its own colour
 * would put two competing `text-*` utilities on one element, where the winner is decided by
 * stylesheet order rather than by the screen that asked.</p>
 *
 * <p>Cash is green because every till in the world is, which is the one association on this grid that
 * costs nothing to learn. The two payment rails have their own tones a layer up, in `sale-draft.ts`,
 * because that is where a card stops being made of cash.</p>
 *
 * <p>Full literal class strings, never built by interpolation: Tailwind's scanner matches source
 * text rather than evaluated output, so a `` `text-metal-${x}` `` would ship with no styles at
 * all.</p>
 */
const KIND_TONES: Record<ValuableKind, string> = {
  Cash: 'text-tender-cash',
  GoldCoin: 'text-tender-gold',
  Gold: 'text-tender-gold',
  SilverBar: 'text-tender-silver',
  GoldJewelry: 'text-tender-gold',
};

export function kindTone(kind: ValuableKind): string {
  return KIND_TONES[kind];
}

/** True when the kind is counted in pieces rather than weighed or counted as money. */
export function isCountedInPieces(kind: ValuableKind): boolean {
  return kind === 'GoldCoin';
}

/**
 * Which second step a kind needs — exactly one of the three, always.
 *
 * Mirrors `ValuableRef.IsValid()`. Kept here rather than in each picker because a screen that got it
 * wrong would offer 22-karat lira, and the only thing that says so is a 400 after the seller has
 * filled the rest of the form in.
 */
export function needsCurrency(kind: ValuableKind): boolean {
  return kind === 'Cash';
}

export function needsCoin(kind: ValuableKind): boolean {
  return kind === 'GoldCoin';
}

export function needsPurity(kind: ValuableKind): boolean {
  return !needsCurrency(kind) && !needsCoin(kind);
}

/**
 * Builds a reference from a form's three discriminator fields, keeping only the one the kind needs.
 *
 * The counterpart to {@link needsCurrency}/{@link needsCoin}/{@link needsPurity}, and the mirror of
 * `ValuableRef.From` on the server, whose own remark is the reason this exists: every caller that
 * spelled the reconstruction out by hand was three chances to forget one of them. A form keeps the
 * fields the seller last touched — switch from a coin to hurda and `goldCoinId` is still sitting
 * there — so dropping the ones this kind does not need is the whole job. Sent unfiltered, the
 * backend rejects the payload for naming two discriminators at once.
 */
export function valuableRefOf(
  kind: ValuableKind,
  parts: {
    currency?: SettlementUnit | null;
    purity?: Karat | null;
    goldCoinId?: number | null;
  },
): ValuableRef {
  return {
    kind,
    currency: needsCurrency(kind) ? (parts.currency ?? null) : null,
    purity: needsPurity(kind) ? (parts.purity ?? null) : null,
    goldCoinId: needsCoin(kind) ? (parts.goldCoinId ?? null) : null,
  };
}

/**
 * How many decimals an input for this kind's quantity accepts.
 *
 * Coins are whole things. Half a çeyrek is not a thing a drawer can hold, and an input that accepts
 * one invites a count nobody can reconcile against the tray.
 */
export function quantityDigits(kind: ValuableKind): number {
  return isCountedInPieces(kind) ? 0 : 2;
}

/**
 * The unit written after a quantity box, or <c>null</c> when the number already carries its own.
 *
 * <p>Beside {@link quantityDigits} and {@link isCountedInPieces} because they answer one question
 * between them, and a control that pairs "adet" with two decimals is the failure they exist to stop.</p>
 *
 * <p><b>Money gets nothing.</b> A cash box runs in `p-inputnumber`'s currency mode, which prints the
 * symbol where the locale wants it: after the number in tr-TR, before it in en-US. Appending a word
 * as well gave "5.445,00 Tutar", which names the field a second time and calls it a unit.</p>
 */
export function quantitySuffixKey(kind: ValuableKind): string | null {
  if (needsCurrency(kind)) return null;

  return isCountedInPieces(kind) ? 'valuable.pieces' : 'valuable.grams';
}

/** What a unit price is per — "/gr", "/adet" — or nothing for money, whose rate is per unit of itself. */
export function perUnitSuffix(kind: ValuableKind, t: TranslateFn): string {
  const key = quantitySuffixKey(kind);

  return key === null ? '' : `/${t(key)}`;
}

/**
 * One unit's agreed price with what it is per — "₺3.846,15/gr", "₺42.987,36/adet", "₺41,2537".
 *
 * <p><b>Money is priced as a kur</b>, through {@link formatRate}: a lira on a dollar fiş is $0,0243,
 * and at money's two places it read $0,02.</p>
 *
 * <p><b>The denominator is written because a bare figure beside a weight is read as the day's has
 * rate</b>, and on a hurda line the two are routinely a thousand lira apart: "10,00 gr × ₺6.000,00" was
 * read as the gold price when it was what the seller agreed per gram on the scale. The basket, the fiş
 * and the line dialog all print this, and one of them had drifted to "₺6.000,00 / gr" — so it is spelled
 * once, here, with no spaces.</p>
 *
 * @param kind What the price is per, or null for a barcoded piece, whose price is the piece's.
 */
export function formatUnitPrice(
  price: number,
  kind: ValuableKind | null,
  currency: CurrencyUnit,
  locale: string,
  t: TranslateFn,
): string {
  const money =
    kind === 'Cash' ? formatRate(price, locale, currency) : formatMoney(price, locale, currency);

  return kind === null ? money : `${money}${perUnitSuffix(kind, t)}`;
}

/**
 * What a counter calls a substance on a button — "Altın", "Sarrafiye", "Gümüş Külçe".
 *
 * <p>Both baskets, the fiş and the day's goods read it, so the same thing cannot be called two names
 * depending on which screen it is on. It is deliberately not `valuable.kind.*`: that is the longer form
 * a drawer row reads by, and it does not fit a 105 px button.</p>
 *
 * <p>One key set serves both enums because every {@link ValuableKind} is spelled exactly like its
 * {@link TenderKind} — the substance of a tender is the identity on all four.</p>
 */
export function kindLabelKey(kind: ValuableKind | TenderKind): string {
  return `sale.tenderKind.${kind}`;
}

/**
 * The currency a quantity box should print itself in, or <c>null</c> for a plain number.
 *
 * <p>Null for anything weighed or counted, and null for a metal unit even though it is a
 * {@link SettlementUnit}: `Intl` throws on "PureGoldGram" while the formatter is being constructed,
 * which takes down the view rather than the cell.</p>
 */
export function quantityCurrency(
  kind: ValuableKind,
  unit: SettlementUnit | null,
): CurrencyUnit | null {
  if (!needsCurrency(kind) || unit === null || isMetalUnit(unit)) return null;

  return unit;
}

/**
 * The four signals a quantity box needs, derived from the valuable it is counting.
 *
 * <p><b>One helper because it is one question.</b> A drawer entry, a transfer line and a sale line
 * are the same box asking the same thing about the same substance, and all three had a verbatim copy
 * of these four computeds. The pure rules below were already shared; only the signal wrappers were
 * pasted, which is the half that silently drifts — the `Intl` guard in {@link quantityCurrency} has
 * to stay in front of every one of them or a "PureGoldGram" tears down the dialog rather than the
 * field.</p>
 *
 * <p>Call it from a field initialiser: {@link injectT} needs the component's injection context.</p>
 *
 * @param kind What is being counted.
 * @param unit The settlement unit, for the kinds that carry one. Null for anything weighed.
 */
export function injectQuantityInput(
  kind: () => ValuableKind,
  unit: () => SettlementUnit | null,
): QuantityInput {
  const t = injectT();
  const currency = computed(() => quantityCurrency(kind(), unit()));

  return {
    currency,
    mode: computed<InputNumberMode>(() => (currency() !== null ? 'currency' : 'decimal')),
    suffix: computed(() => {
      const key = quantitySuffixKey(kind());

      return key === null ? '' : ` ${t(key)}`;
    }),
    fractionDigits: computed(() => quantityDigits(kind())),
  };
}

/** What {@link injectQuantityInput} hands back — one binding per `p-inputnumber` input. */
export interface QuantityInput {
  /** ISO code for currency mode, or null when the quantity is not money. */
  readonly currency: Signal<CurrencyUnit | null>;
  readonly mode: Signal<InputNumberMode>;
  /** The unit written after the number, for the things money has no symbol for. */
  readonly suffix: Signal<string>;
  readonly fractionDigits: Signal<number>;
}

/**
 * True when the valuable is money already denominated in the currency the document is quoted in — a
 * lira line on a lira fiş, which is most of them.
 *
 * `quotedIn` is any money rather than only the three a fiş can be rung up in: a recorded leg names its
 * own money, and a currency is at par with itself whichever one it is.
 *
 * There is no rate between a currency and itself. The backend says so outright
 * (`ValuationService.ValueCashAsync` returns `rate: 1`), so a unit price field here can only ever be
 * shown at 1 — and, being editable, could be typed at 1,05, booking 100 lira of cash as 105 lira of
 * value with nothing downstream to catch it. Asking the seller to confirm that a lira is a lira is
 * the cost even when they don't.
 */
export function isPricedAtPar(
  kind: ValuableKind,
  currency: SettlementUnit | null,
  quotedIn: CurrencyUnit,
): boolean {
  // Nullable because `ValuableRef.currency` is: every kind but `Cash` carries null there, and the
  // callers that ask this about a whole basket row would otherwise have to assert a value they know
  // is absent. The kind is checked first, so null never reaches the comparison.
  return needsCurrency(kind) && currency === quotedIn;
}

/**
 * The minted-coin catalog, fetched once and shared.
 *
 * Provided at the root rather than per-component: the drawer list, the drawer card and the movement
 * dialog all name coins, and three copies would be three requests for eight rows that change about
 * never. The backend caches it too — this is about the round trip, not the query.
 */
@Service()
export class GoldCoinCatalog {
  private readonly api = inject(GoldCoinsService);

  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getGoldCoins(),
  });

  /**
   * Every coin, retired ones included — a drawer that holds one still has to name it.
   *
   * `hasValue()`, not `value() ?? []`: in Angular 22 `value()` THROWS while the resource is in an
   * error state, so `??` never runs. This catalog is injected by the POS counter, the drawer screens
   * and every picker — one failed catalog request would have thrown inside change detection and taken
   * all of them down together instead of degrading to unnamed coins.
   */
  readonly coins = computed<GoldCoinDto[]>(() =>
    this.resource.hasValue() ? this.resource.value() : [],
  );

  /**
   * The coins a picker may offer.
   *
   * Retired coins are dropped here and only here: offering one invites a drawer row for a coin whose
   * price nobody quotes, while filtering them out of {@link byId} would leave the tenant's own metal
   * rendering as "unknown".
   */
  readonly selectableCoins = computed(() => this.coins().filter((c) => c.isActive));

  readonly byId = computed(() => new Map(this.coins().map((c) => [c.id, c])));

  readonly isLoading = this.resource.isLoading;
}

/**
 * Names a valuable the way a jeweler says it: "Çeyrek", "22K Hurda", "Gram Altın", "TL".
 *
 * A method on an injectable rather than a pipe, because it needs both the translation function and
 * the coin catalog — and because the same string is wanted in aria-labels and dialog titles, where a
 * pipe cannot reach.
 *
 * Both methods take {@link ValuableRef}, not `ValuableRefDto`: they read the four discriminators and
 * never the server's `assetKey`, so a screen naming a valuable it has just built out of a form should
 * not have to invent one. A DTO still satisfies the narrower type.
 */
@Service()
export class ValuableNamer {
  private readonly catalog = inject(GoldCoinCatalog);
  private readonly locale = inject(LOCALE_ID);
  private readonly t = injectT();

  label(asset: ValuableRef): string {
    switch (asset.kind) {
      case 'Cash':
        return asset.currency
          ? this.t(`settlementUnit.${asset.currency}`)
          : this.t('valuable.kind.Cash');

      case 'GoldCoin': {
        const coin = asset.goldCoinId ? this.catalog.byId().get(asset.goldCoinId) : undefined;

        // Falls back to the key rather than to a made-up name: a coin missing from the catalog is
        // one the tenant must be able to see is missing.
        return coin ? this.t(`goldCoin.${coin.code}`) : this.t('valuable.unknownCoin');
      }

      case 'Gold':
        // Gram altın is 24 ayar — what a jeweler calls it, and what the price boards call it. Gold
        // of any other karat is hurda: it only ever comes in, and that is what the tenant calls it.
        if (asset.purity === GRAM_GOLD_KARAT) return this.t('valuable.gramGold');

        return asset.purity
          ? `${asset.purity} ${this.t('valuable.scrap')}`
          : this.t('valuable.scrap');

      default:
        return asset.purity
          ? `${asset.purity} ${this.t(`valuable.kind.${asset.kind}`)}`
          : this.t(`valuable.kind.${asset.kind}`);
    }
  }

  /**
   * Formats a quantity in the unit its kind is actually counted in — money, grams or pieces.
   *
   * The one place that reads the kind. A component that guessed would print "5,00 gr" over five
   * çeyrek, or "12.400 adet" over the till, and neither looks wrong enough to be noticed.
   */
  quantity(asset: ValuableRef, quantity: number): string {
    const unit = asset.currency ?? 'TRY';

    // A cash reference carries a money unit and never a metal one — `ValuableRef.IsValid` refuses
    // anything else and the picker offers only currencies. The guard is here because the generated
    // `SettlementUnit` spans both, and `Intl` answers a metal unit with a `RangeError` thrown while
    // the formatter is being *constructed* — inside change detection, so it takes the view down
    // rather than the cell. One branch, and the whole failure mode is gone; a metal unit that
    // somehow reached here falls through to grams, which is what it is.
    if (asset.kind === 'Cash' && !isMetalUnit(unit)) {
      return formatMoney(quantity, this.locale, unit);
    }

    if (isCountedInPieces(asset.kind)) {
      return `${formatNumber(quantity, this.locale, '1.0-0')} ${this.t('valuable.pieces')}`;
    }

    return `${formatGrams(quantity, this.locale)} ${this.t('valuable.grams')}`;
  }
}
