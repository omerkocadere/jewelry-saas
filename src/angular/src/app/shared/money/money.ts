import { formatNumber } from '@angular/common';
import type { DisplayCurrency, FineMetal, SettlementUnit } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import type { FlagOption } from '@shared/types';

/**
 * Everything this app knows about an amount of money or metal: what the units are, what they are
 * called, how a figure in one of them is spelled, and what colour a balance is drawn in.
 *
 * <p>It was five files in four folders — `pipes/app-currency`, `pipes/gram`, `valuables/settlement`,
 * `constants/currency` and a namer — because the tree was split by <b>what a thing is</b> (a pipe, a
 * util, a constant) rather than by <b>what it is about</b>. One subject scattered that way is not a
 * filing problem: it is how the lira symbol came to be written out by hand in two places, the
 * two-decimal gram rule in two more, the "is this a number" guard in three, and two independent
 * `Intl.NumberFormat` caches ended up rendering the two halves of the same table row.</p>
 *
 * <p>Pure — no Angular decorators. The bindings live next door in `money.pipe.ts`; callers that build
 * plain strings rather than template bindings (a valuable namer, a chart label, an input suffix)
 * reach these directly and get output identical to the pipes'.</p>
 */

// ── Units ───────────────────────────────────────────────────────────────────

/**
 * The units a current account can be denominated in, in the order a jeweler thinks of them.
 *
 * Mirrors `Domain/Valuables/SettlementUnit.cs`. Kept as an explicit list rather than derived from
 * the generated enum object so the order is ours: lira first because almost everything settles in
 * it, gold next because that is the second register a tenant actually runs, and the currencies it
 * merely accepts after.
 */
export const SETTLEMENT_UNITS: readonly SettlementUnit[] = [
  'TRY',
  'PureGoldGram',
  'USD',
  'EUR',
  'GBP',
  'PureSilverGram',
] as const;

/** Grams of fine metal, as opposed to money. */
export type MetalUnit = Extract<SettlementUnit, 'PureGoldGram' | 'PureSilverGram'>;

/**
 * The settlement units that are money — the ones `Intl` can format and label.
 *
 * <p>A separate name because it is a separate capability, and the type is what enforces it: every
 * `Intl.NumberFormat` call in this file wants an ISO 4217 code, and `SettlementUnit` is not one.
 * Callers holding a settlement unit narrow with {@link isMetalUnit} first, which is exactly what
 * {@link SettlementPipe} does.</p>
 */
export type CurrencyUnit = Exclude<SettlementUnit, MetalUnit>;

const METAL_UNITS = new Set<SettlementUnit>(['PureGoldGram', 'PureSilverGram']);

/**
 * True for grams of fine metal.
 *
 * <p>A type guard, not a bare boolean: narrowing in the caller is what makes "branch on this before
 * you format" a rule the compiler applies rather than one a docblock asks for. `else` gives back a
 * {@link CurrencyUnit}, which is what {@link formatMoney} and {@link currencySymbol} take.</p>
 */
export function isMetalUnit(unit: SettlementUnit): unit is MetalUnit {
  return METAL_UNITS.has(unit);
}

// ── Formatting ──────────────────────────────────────────────────────────────

/**
 * Metal grams render at exactly two decimals app-wide — a weighed gram and a has gram alike.
 *
 * <p>This is how a has figure <i>reads</i>, not how it is held: the backend computes and stores fine
 * grams at three decimals (`ValuationMath.FineGramsOf`, `(12,3)`) and the client keeps summing and
 * comparing those untouched figures. Only the printed face is rounded, so a column of has can differ
 * from its printed total by 0,01 — the same way a column of lira does.</p>
 *
 * Exported as the raw `digitsInfo` because a couple of callers feed it to `DecimalPipe` rather than
 * formatting through {@link formatGrams} — `SummaryCard` picks a format per value kind.
 */
export const GRAM_DIGITS_INFO = '1.2-2';

/**
 * True when a value is a number worth printing.
 *
 * <p>Guarded on <i>finite</i>, not merely on NaN: these figures come out of arithmetic over counts
 * that can be zero, and both formatters render the infinities — `Intl` gives "∞", and a cell reading
 * "∞ ₺" is worse than one reading nothing. An empty cell is the honest answer for a price, a weight
 * or a balance that is not one.</p>
 */
export function isFiniteAmount(value: number | null | undefined): value is number {
  return value != null && Number.isFinite(value);
}

/** Grams of metal, weighed or fine: `14,20`. The unit itself is the caller's to append. */
export function formatGrams(value: number, locale: string): string {
  return formatNumber(value, locale, GRAM_DIGITS_INFO);
}

/**
 * The smallest has figure that still prints as something other than zero — 0,005 g rounds up to
 * "0,01" — less half a milligram.
 *
 * <p>Fine grams arrive at three decimals, so every real figure is a whole number of milligrams and
 * nothing lies between 0,004 (prints "0,00") and 0,005 (prints "0,01"). The half-milligram is for
 * the double, not the ledger: 1,505 − 1,5 is 0,004999999999999893 in floating point, and a floor of
 * exactly 0,005 would read that fiş as no movement while its card printed "0,01".</p>
 *
 * <p>What it is for: two has figures that both arrived rounded to three places subtract to exactly
 * zero in decimal and to something like 1e-16 in a double, and a figure under the printed precision
 * renders "0,00". Without a floor that residue reads as a direction, and a card prints "+0,00 Has" —
 * a gain of none, where the honest answer is none.</p>
 */
export const NEGLIGIBLE_FINE_GRAMS = 0.0045;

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
 * `decimals` places, halves away from zero — the rule `Math.Round(…, MidpointRounding.AwayFromZero)`
 * applies on the backend, and the one `ValuationMath` rounds every has figure by.
 *
 * <p>`Math.round` alone rounds halves toward +∞, which agrees with away-from-zero on positives and
 * disagrees on every negative one: it turns −2.345 into −2.34 where the backend gives −2.35. A
 * purchase fiş's residual is negative and so is a losing fiş's profit, so the sign is folded out
 * first and back in after.</p>
 *
 * <p><b>Normalised to fifteen significant digits first.</b> {@link shiftPoint} keeps a figure's
 * decimal spelling exact, but the callers multiply before they round — a unit price by a quantity, a
 * card line by its share — and the binary error is already in the product by then: 1.007 × 0,975 is
 * `981.8249999999999` in a double, which rounds to 981,82 while the backend's `decimal` holds 981,825
 * and writes 981,83. Fifteen digits is what a double always carries faithfully, and every product
 * this app rounds — a four-decimal price by a two- or three-decimal quantity — fits in it, so the
 * re-read lands on the decimal the server is working with and the residue past it is dropped.</p>
 *
 * <p>Here rather than in the basket that first needed it: a fiş's has totals are the same kind of
 * figure, added on a different screen, and two copies of this rule are two chances for the counter
 * and the receipt to disagree in the third decimal.</p>
 */
export function roundAwayFromZero(value: number, decimals: number): number {
  if (!Number.isFinite(value)) return value;

  const shifted = shiftPoint(Number(value.toPrecision(15)), decimals);
  const rounded = shifted < 0 ? -Math.round(-shifted) : Math.round(shifted);

  return shiftPoint(rounded, -decimals);
}

/**
 * The places a unit price keeps — `ValuationMath.RoundUnitPrice` on the backend.
 *
 * <p>Wider than money's two because a unit price can be a kur: a lira priced in dollars is 0,0243,
 * and two decimals made it 0,02 — every lira taken on a dollar fiş counted 18% short. A gram or a
 * coin is priced to the kuruş and never reaches the extra places.</p>
 */
export const UNIT_PRICE_DECIMALS = 4;

// ── Earnings ────────────────────────────────────────────────────────────────

/**
 * The units a fiş can earn in, in the order a jeweler reads them: the two metals, then money.
 *
 * <p>A gold fiş earns has altın, a silver one has gümüş, and a watch earns the currency it was bought
 * in. The server sends one row per unit and never adds them; this is the order every screen stacks
 * them in, so "Altın kârı" is never second on one screen and first on the next.</p>
 */
const EARNING_UNITS: readonly SettlementUnit[] = [
  'PureGoldGram',
  'PureSilverGram',
  'EUR',
  'USD',
  'TRY',
  'GBP',
] as const;

/** Orders two units the way {@link EARNING_UNITS} does. */
export function compareEarningUnits(a: SettlementUnit, b: SettlementUnit): number {
  return EARNING_UNITS.indexOf(a) - EARNING_UNITS.indexOf(b);
}

/**
 * Rows that each earn in a unit, in the order {@link EARNING_UNITS} reads them — a new array, the
 * caller's own left as it was.
 *
 * <p>Three screens each sorted their profit lines by hand with {@link compareEarningUnits}, and the
 * one that forgets is the one where "Altın kârı" comes second.</p>
 */
export function byEarningUnit<T extends { readonly unit: SettlementUnit }>(
  rows: readonly T[],
): T[] {
  return [...rows].sort((a, b) => compareEarningUnits(a.unit, b.unit));
}

/**
 * The unit a has figure in this register is written in.
 *
 * <p>The client half of `FineMetalExtensions.ToSettlementUnit`. The server says which register a
 * figure is in with {@link FineMetal}; every formatter here speaks {@link MetalUnit}, and this is the
 * one crossing between the two.</p>
 */
export function fineMetalUnit(metal: FineMetal): MetalUnit {
  return metal === 'Gold' ? 'PureGoldGram' : 'PureSilverGram';
}

/**
 * What a has figure is a number of — "has" for gold, "has gümüş" for silver.
 *
 * <p>The two are never the same word. A silver fiş that printed "5,000 has" would read as five grams
 * of gold to anyone who did not open it, which is ninety times the money.</p>
 */
export function fineUnitKey(metal: MetalUnit): string {
  return `fineUnit.${metal}`;
}

/** A has figure with its metal: `1,71 has`, `5,00 has gümüş`. */
export function formatFine(
  value: number,
  metal: MetalUnit,
  locale: string,
  t: TranslateFn,
): string {
  return `${formatGrams(value, locale)} ${t(fineUnitKey(metal))}`;
}

/**
 * What something earned, signed, in its own unit: `+0,05 has`, `−5,00 has gümüş`, `+100,00 €`.
 *
 * <p><b>The one spelling of a profit.</b> The fiş, the fiş list, the day's tiles and the rankings all
 * print through this, so a fiş's figure and the total it feeds cannot be written two ways. A plus is
 * written because a profit is read as a verdict; a minus comes from the formatter itself.</p>
 *
 * <p>Signed from {@link printedEarning}, never from the stored figure — see there.</p>
 */
export function formatEarning(
  value: number,
  unit: SettlementUnit,
  locale: string,
  t: TranslateFn,
): string {
  const shown = printedEarning(value);
  const sign = shown > 0 ? '+' : '';

  return isMetalUnit(unit)
    ? `${sign}${formatFine(shown, unit, locale, t)}`
    : `${sign}${formatMoney(shown, locale, unit)}`;
}

/**
 * A profit as it is printed: two decimals, away from zero — a has figure at {@link GRAM_DIGITS_INFO}
 * and money at its own two.
 *
 * <p><b>The sign and the colour are read off this, not off the stored figure.</b> The ledger holds
 * has at three decimals and a fixed-cost money profit at more, so a fiş can earn −0,001 has. Signed
 * from that, it printed "0,00 has" in red — the formatter drops the minus once the digits it shows
 * are all zero — and +0,003 printed "+0,00 has" in green: a gain of none, drawn as a verdict.
 * {@link formatEarning} and {@link signToneClass} both ask this, so the plus, the colour and the
 * digits cannot disagree about the same figure.</p>
 */
function printedEarning(value: number): number {
  return roundAwayFromZero(value, 2);
}

/**
 * An amount in whatever it is denominated in: grams with a `gr` after them, money with its symbol.
 *
 * <p><b>Which of the two is one decision, made here.</b> Reaching {@link formatGrams} or
 * {@link formatMoney} directly is fine — deciding *between* them a second time is not, and the
 * `' gr'` suffix and the `'TRY'` default had ended up in two files. {@link SettlementPipe} is this
 * function with a guard and a sign flag around it.</p>
 */
export function formatSettlement(
  value: number,
  locale: string,
  unit: SettlementUnit | DisplayCurrency | null | undefined,
): string {
  const denomination = unit ?? 'TRY';

  return isMetalUnit(denomination)
    ? `${formatGrams(value, locale)} gr`
    : formatMoney(value, locale, denomination);
}

/**
 * Money renders a row at a time — a basket, a balance list, a day's tenders — so the formatters are
 * kept rather than rebuilt: constructing one costs ~34µs against ~0.5µs to reuse. The locale is
 * fixed for the tab (`setLanguage()` reloads) and the app deals in four currencies at two widths —
 * money and a kur — so this holds at most eight entries.
 */
const FORMATTERS = new Map<string, Intl.NumberFormat>();

function formatter(locale: string, currency: string, maxFractionDigits = 2): Intl.NumberFormat {
  const key = `${locale}|${currency}|${maxFractionDigits}`;
  let cached = FORMATTERS.get(key);

  if (!cached) {
    cached = new Intl.NumberFormat(locale, {
      style: 'currency',
      currency,
      currencyDisplay: 'narrowSymbol',
      minimumFractionDigits: 2,
      maximumFractionDigits: maxFractionDigits,
    });
    FORMATTERS.set(key, cached);
  }

  return cached;
}

/**
 * An amount of money with its symbol, where the locale puts it: `12.450,00 ₺`, `$100.00`.
 *
 * <p>`Intl` directly, not `@angular/common`'s `formatCurrency`: the narrow symbol can only be got
 * from `getCurrencySymbol`, which Angular 22 deprecates with the note "Angular recommends relying on
 * the `Intl` API for i18n" — as it does for the whole locale-data getter family. Output is identical
 * either way (checked across the three locales × three currencies).</p>
 *
 * <p><b>`currency` must be an ISO 4217 code.</b> `Intl.NumberFormat` throws `RangeError` on anything
 * else, and thrown inside change detection that tears down the whole view rather than one cell.
 * {@link CurrencyUnit} rather than `string` is what stops that at the compiler: a caller holding a
 * {@link SettlementUnit} (it spans `PureGoldGram` too) has to branch on {@link isMetalUnit} to get
 * here at all, which is what {@link SettlementPipe} does.</p>
 */
export function formatMoney(value: number, locale: string, currency: CurrencyUnit): string {
  return formatter(locale, currency).format(value);
}

/**
 * One unit of money priced in another — a kur: `41,2537 ₺`, `$0.0243`.
 *
 * <p>Up to {@link UNIT_PRICE_DECIMALS} places and never fewer than money's two, so a whole-kuruş kur
 * reads like any other price and a lira in dollars does not print as $0.02.</p>
 */
export function formatRate(value: number, locale: string, currency: CurrencyUnit): string {
  return formatter(locale, currency, UNIT_PRICE_DECIMALS).format(value);
}

/**
 * Just the symbol: `₺`, `$`, `€`, `£`.
 *
 * <p>For the places that label a control rather than print a figure — a picker option, the suffix on
 * a price input. Those two used to carry their own hand-written `{ TRY: '₺', … }` tables, which is a
 * currency the app can format but cannot label the moment a fifth one is added.</p>
 *
 * <p>No locale parameter, unlike {@link formatMoney}: only the <i>placement</i> and the separators
 * move between locales, not the narrow symbol. Verified for all four units across `tr-TR`, `en-US`
 * and `de-DE` — identical in every case.</p>
 *
 * <p><b>{@link CurrencyUnit}, not {@link SettlementUnit}.</b> It took the wider type and looked like
 * it handled the difference — the `?? currency` below reads as a fallback for a unit `Intl` cannot
 * name. It is unreachable: `Intl.NumberFormat` throws `RangeError: Invalid currency code` while it
 * is being <i>constructed</i>, so `formatToParts` is never reached and neither is the `??`. Nothing
 * passed a metal unit today, which is the only reason it never fired. The narrower type is the fix —
 * the call the docblock forbade now does not compile.</p>
 */
export function currencySymbol(currency: DisplayCurrency | CurrencyUnit): string {
  return (
    formatter('en', currency)
      .formatToParts(0)
      .find((part) => part.type === 'currency')?.value ?? currency
  );
}

// ── Presentation ────────────────────────────────────────────────────────────

/**
 * The display currencies a tenant can keep books in, for the pickers that offer the choice.
 *
 * The euro carries the EU flag, not a member state's: it borrowed `de` while the asset set had no
 * `eu`, which labelled the currency as Germany's on the one screen that also shows `de` for the
 * German *language*.
 */
export const CURRENCY_OPTIONS: FlagOption<DisplayCurrency>[] = (
  [
    ['TRY', 'tr'],
    ['USD', 'us'],
    ['EUR', 'eu'],
  ] as const
).map(([value, flagCode]) => ({ label: `${currencySymbol(value)} ${value}`, value, flagCode }));

/**
 * The settlement units a drawer can accept — what a bank account may be denominated in.
 *
 * <p><b>Derived from {@link CURRENCY_OPTIONS}, not listed again.</b> The server's rule is
 * `SettlementUnitExtensions.CanBeValuedInHas`, defined as "this unit has a `DisplayCurrency`" — so
 * the units a drawer can value are exactly the display currencies, and restating them by hand is how
 * sterling ended up on a picker whose every submission the validator refused.</p>
 *
 * <p>Sterling is absent deliberately: a balance may be <i>carried</i> in it, but `IExchangeRateService`
 * has no pair for it, so nothing can say what it is worth in has and it cannot enter a drawer at all.
 * That is also why it is the list of cash a drawer holds (`valuablesOf`): offering a sterling banknote
 * would only move the refusal one tap later.</p>
 *
 * <p>Typed {@link DisplayCurrency}, which is what the server's rule says these are — so a caller can
 * hand one to the rate feed, and still pass it anywhere a {@link SettlementUnit} is wanted.</p>
 */
export const SETTLEMENT_UNITS_VALUED_IN_HAS: readonly DisplayCurrency[] = CURRENCY_OPTIONS.map(
  (option) => option.value,
);

/**
 * The settlement units as a picker's options, labelled in the caller's language.
 *
 * <p>Beside {@link SETTLEMENT_UNITS} and {@link CURRENCY_OPTIONS} because five screens built this
 * same list by hand, which put the `settlementUnit.` key prefix in five files: renaming it was a
 * five-file edit with nothing to catch a missed one, and the five dropdowns could drift into
 * different orders on screens the same seller moves between.</p>
 */
export function settlementUnitOptions(t: TranslateFn): { value: SettlementUnit; label: string }[] {
  return SETTLEMENT_UNITS.map((value) => ({ value, label: t(`settlementUnit.${value}`) }));
}

/**
 * The colour a balance is drawn in: positive means the customer owes us, which is the one the tenant
 * acts on.
 *
 * Colour never carries the meaning by itself — every caller prints the number and, where there is
 * room, the word. This only makes the debt findable while scanning a list on a phone.
 */
export function balanceToneClass(balance: number): string {
  if (balance > 0) return 'text-accent-error';
  if (balance < 0) return 'text-accent-success';
  return 'text-muted-color';
}

/** Which way an open balance runs: the other side's debt to the tenant, or the tenant's to them. */
export type BalanceDirection = 'owedToUs' | 'owedByUs';

/**
 * Who owes whom on an open balance — the words' half of {@link balanceToneClass}, and the one place
 * the sign is read for them: positive is what the other side owes the tenant.
 *
 * <p>The direction and not a sentence, because the screens word it differently on purpose: a caption
 * after the figure on the card's own page ("Owes us"), the start of a line in a supplier's standing
 * ("They owe us 300,00 $"). Each maps this to its own keys, and a `Record` over it is what keeps a
 * screen from wording one direction and forgetting the other.</p>
 *
 * <p>Asked of an open balance only: a settled register is not in the list at all, and every caller
 * says "settled" for the empty list rather than for a nought.</p>
 */
export function balanceDirection(balance: number): BalanceDirection {
  return balance > 0 ? 'owedToUs' : 'owedByUs';
}

/**
 * The colour a profit or a gain is drawn in: positive is better, which is the ordinary rule.
 *
 * <p><b>The inverse of {@link balanceToneClass}, and the two are not interchangeable.</b> That one
 * colours debts, where a positive number is money owed to the tenant and therefore the thing to chase;
 * this one colours what the tenant earned, where positive is simply good. Nine screens spelled this out
 * as three `[class.…]` bindings each, repeating the value expression — and its `?? 0` — three times
 * per site, which is how one of them ended up with no neutral arm at all.</p>
 *
 * <p>Colour never carries the meaning by itself: every caller prints the signed number beside it —
 * through {@link formatEarning}, so the tone is read off the same printed figure
 * ({@link printedEarning}): a profit that prints as nought is drawn as nought.</p>
 */
export function signToneClass(value: number | null | undefined): string {
  const shown = value === null || value === undefined ? 0 : printedEarning(value);
  if (shown === 0) return 'text-muted-color';

  return shown > 0 ? 'text-accent-success' : 'text-accent-error';
}

/**
 * The frontend spelling of the backend's `CurrentAccount.Exceeds` — one balance against the
 * customer's risk limit, in one unit.
 *
 * <p>A flag, not a block: the POS warns off this and never refuses the sale — the jeweler at the
 * counter knows things the limit does not. A limit in lira says nothing about gold, so a unit
 * mismatch is simply "no answer"; and the limit is a ceiling the customer may <i>reach</i>, not one
 * they must stay under — `&gt;`, never `&gt;=`. Change either rule in both spellings or the badge on
 * the balances list and the warning at the counter will disagree about the same customer.</p>
 */
export function exceedsCreditLimit(
  creditLimit: number | null | undefined,
  creditLimitUnit: SettlementUnit | null | undefined,
  unit: SettlementUnit,
  balance: number,
): boolean {
  return creditLimit != null && creditLimitUnit === unit && balance > creditLimit;
}
