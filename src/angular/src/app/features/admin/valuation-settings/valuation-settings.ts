import { DatePipe, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  inject,
  linkedSignal,
  LOCALE_ID,
  type WritableSignal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { applyEach, form, validate, type FieldTree, type SchemaPath } from '@angular/forms/signals';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type {
  CashRateDto,
  DisplayCurrency,
  FinenessRateDto,
  GetMetalGramRateParams,
  Karat,
  Provider,
  SaveValuationSettingsCommand,
  ValuationSettingsDto,
} from '@core/api/models';
import { FineMetal, SettlementUnit } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { MAX_MONEY_AMOUNT } from '@core/constants/money.constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { STICKY_CARD_FOOTER, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { atLeast, atMost, requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import {
  DEVIATION_WARNING_PERCENT,
  deviationPercent,
  formatMoney,
  formatRate,
  SettlementPipe,
} from '@shared/money';
import { GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import {
  fromMilyem,
  getKaratFinenessMark,
  getKaratLabel,
  toMilyem,
} from '@shared/utils/product-helpers';
import { GRAM_GOLD_KARAT } from '@shared/valuables/valuable';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';
import { catchError, forkJoin, map, of } from 'rxjs';

/**
 * The smallest and largest milyem a gold box can hold, mirroring
 * `SaveValuationSettingsCommandValidator`.
 *
 * <p><b>Milyem is typed whole</b> — 890, the way a jeweler says it and the way a product's işçilik is
 * typed — and travels as the fraction the API takes, 0,89. `toMilyem` brings a figure in and
 * `fromMilyem` sends it back: the same two the işçilik uses, so the ×1000 lives in one place.</p>
 *
 * <p>The server refuses `<= 0` and `> 1` and keeps three decimals, which is whole milyem. The floor is
 * one milyem rather than a bare "above zero" because that is the smallest positive figure a
 * whole-number box can produce; a fineness of nothing would pay a customer nothing for their gold.</p>
 */
const MIN_MILYEM = 1;
const MAX_MILYEM = 1000;

/** The has itself, in milyem: what an alış may not pass and a satış may not fall under on the has line. */
const PURE_MILYEM = 1000;

/**
 * The ceiling a premium figure may reach, mirroring `ValidationLimits.MaxFineConversion`.
 *
 * <p><b>Above 1000, and only on a figure that is charged.</b> A certified gram altın or a stamped silver
 * bar changes hands above its metal content, so a tenant that sells a gram altın at 1005 is right — and a
 * ceiling of 1000 would refuse the premium outright. What a tenant pays and counts never passes the metal
 * itself, gold's alış and çarpan included; only a gold satış and every figure of a silver bar may go
 * above. Two thousand is a digit-slip guard rather than a market view: nothing trades at twice its
 * weight in has.</p>
 */
const MAX_PREMIUM_MILYEM = 2000;

/**
 * The smallest and largest figure a sarrafiye box can hold, mirroring the coin rules of
 * `SaveValuationSettingsCommandValidator`.
 *
 * <p>A coin's three figures are has grams per <i>piece</i>, not a milyem on a gram, so they run far
 * past 1: a çeyrek counts 1,605, a beşibirlik 33. The server refuses `<= 0` and `>= 1000` and keeps
 * three decimals; the floor is the smallest positive figure a three-decimal box can produce and the
 * ceiling the largest, because past three figures the number is a slipped decimal point.</p>
 */
const MIN_COIN_FIGURE = 0.001;
const MAX_COIN_FIGURE = 999.999;

/** What the sheet takes for one figure, and how many decimals its box shows and keeps. */
interface FigureBounds {
  readonly min: number;
  readonly max: number;
  readonly minFractionDigits: number;
  readonly maxFractionDigits: number;
}

/**
 * Every box on the sheet, by the card it sits on.
 *
 * <p>One table for the schema and the boxes alike: the rules below validate against these bounds, and
 * the template hands the same row to its box for its decimals. The decimals follow the server: none on
 * a milyem, three on a coin's has grams, and a has fiyatı shown as money.</p>
 *
 * <p><b>The bounds are the schema's alone.</b> A box used to be handed them too, "so a box cannot reach
 * a value the sheet would then refuse to save" — and PrimeNG's number box keeps to a bound by moving
 * the figure: as focus left it, a satış milyemi typed as 93 for 0,93 became 1,000 and a has fiyatı of 0
 * became 0,0001, and the sheet saved the moved figure without a word (the sheet was typed as fractions
 * then; a bound moves a figure whatever the unit). The rules are `atLeast` /
 * `atMost`, which refuse the figure and leave it in the box; all a box is told is `[min]="0"`, which
 * keeps the minus sign out.</p>
 */
const BOUNDS = {
  // What gold is bought and counted at — never over the metal itself.
  gold: { min: MIN_MILYEM, max: MAX_MILYEM, minFractionDigits: 0, maxFractionDigits: 0 },
  // What gold is charged: gram altın's premium is the reason this one ceiling is higher.
  goldSell: {
    min: MIN_MILYEM,
    max: MAX_PREMIUM_MILYEM,
    minFractionDigits: 0,
    maxFractionDigits: 0,
  },
  coin: {
    min: MIN_COIN_FIGURE,
    max: MAX_COIN_FIGURE,
    minFractionDigits: 3,
    maxFractionDigits: 3,
  },
  silverBar: {
    min: MIN_MILYEM,
    max: MAX_PREMIUM_MILYEM,
    minFractionDigits: 0,
    maxFractionDigits: 0,
  },
  // The has line: alış at most the has itself and satış at least it — buying a gram of has for more than
  // a gram of has, or selling it for less, loses metal on every trade. Mirrors the server's has rule.
  pureGoldBuy: { min: MIN_MILYEM, max: PURE_MILYEM, minFractionDigits: 0, maxFractionDigits: 0 },
  pureGoldSell: {
    min: PURE_MILYEM,
    max: MAX_PREMIUM_MILYEM,
    minFractionDigits: 0,
    maxFractionDigits: 0,
  },
  gramPrice: {
    min: 0.0001,
    max: MAX_MONEY_AMOUNT,
    minFractionDigits: 2,
    maxFractionDigits: 4,
  },
  // Lira either side of the market's kur, to the kuruş and a hundredth of one — never below zero, since
  // under the bid is a loss on every note, and the server's ceiling (10 TL) keeps a figure typed into the
  // wrong box from pricing a note at double.
  currency: { min: 0, max: 10, minFractionDigits: 2, maxFractionDigits: 4 },
} as const satisfies Record<string, FigureBounds>;

/** The three figures of one row, each with the bounds of its own box. */
interface SpreadBounds {
  readonly buy: FigureBounds;
  readonly pure: FigureBounds;
  readonly sell: FigureBounds;
}

/** What each card's rows take — a row's three boxes do not all share one ceiling. */
const SPREADS = {
  gold: { buy: BOUNDS.gold, pure: BOUNDS.gold, sell: BOUNDS.goldSell },
  coin: { buy: BOUNDS.coin, pure: BOUNDS.coin, sell: BOUNDS.coin },
  silverBar: { buy: BOUNDS.silverBar, pure: BOUNDS.silverBar, sell: BOUNDS.silverBar },
} as const satisfies Record<string, SpreadBounds>;

/** The has line with nothing set: the has itself on both sides, so the board quotes the bare has rate. */
const PURE_GOLD_DEFAULT = { buyFineness: PURE_MILYEM, sellFineness: PURE_MILYEM } as const;

/**
 * How old a feed figure may be before the row says so. A day, because the feed moves by the minute on a
 * trading day: a figure that has not moved since yesterday is a pair the feed stopped publishing.
 */
const STALE_FEED_MS = 24 * 60 * 60 * 1000;

/**
 * The feed symbols this screen has a sentence for. Two writers fill the rates table and they name the
 * same instruments differently: the production SQL job (`docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md`
 * — `ALTIN`, `USDPURE`, `DS_EURPURE`, `GUMUSTRY`, `GUMUSUSD`) and `HaremFeedMapper` (`PAREUR`,
 * `GUMTRY`, `GUMUSD`, and the `GUMUSD/EURUSD` cross it derives). Kept beside the sentences rather than
 * guessed from the translation file, so a missing sentence is an edit here and never a raw key on
 * screen.
 */
const KNOWN_FEED_SYMBOLS: ReadonlySet<string> = new Set([
  'ALTIN',
  'USDPURE',
  'DS_EURPURE',
  'PAREUR',
  'GUMUSTRY',
  'GUMTRY',
  'GUMUSUSD',
  'GUMUSD',
  'GUMUSD/EURUSD',
]);

/**
 * One hallmark's three milyem while the sheet is being edited — a gold row and a silver-bar row alike,
 * which are the same three figures on a karat.
 *
 * <p><b>In whole milyem</b> — 890 where the DTO carries 0,89: `hallmarkDraft` brings a row in and
 * `hallmarkRates` sends it back. Nullable where `FinenessRateDto` is not:
 * `p-inputnumber` reports a cleared box as
 * `null`, and a model that could not hold one would take an empty field as a zero and send it. Null is
 * what `requiredWhenTouched` refuses, which is the honest place for "a fineness of nothing" to
 * stop.</p>
 */
interface HallmarkRateDraft {
  readonly purity: Karat;
  buyFineness: number | null;
  sellFineness: number | null;
  pureFineness: number | null;
}

/** One coin's three figures while the sheet is being edited. Nullable for `HallmarkRateDraft`'s reason. */
interface CoinRateDraft {
  readonly goldCoinId: number;
  readonly code: string;
  /** What the market counts one piece as — 1,605 for a çeyrek — and so what the row's reset puts back. */
  readonly catalogPureGoldGrams: number;
  buyPureGoldGrams: number | null;
  sellPureGoldGrams: number | null;
  pureGoldGrams: number | null;
}

/**
 * One metal-and-money pair's has fiyatı while the sheet is being edited.
 *
 * <p><b>Null is a value here, not a gap.</b> It is what "follow the feed" is written as, all the way
 * through to the column: an absent row reads the market. So this box carries no `required` and an empty
 * one is a complete answer — the opposite of every other box on the sheet.</p>
 */
interface FineRateDraft {
  readonly metal: FineMetal;
  readonly currency: DisplayCurrency;
  gramPrice: number | null;
}

/*
 * One model per section, each an object around its array rather than the array itself: the server keys a
 * field error `goldRates[0].buyFineness`, and {@link submitToApi} walks that path from the form's root.
 */
interface GoldSection {
  goldRates: HallmarkRateDraft[];
}
interface CoinSection {
  coinRates: CoinRateDraft[];
}
interface SilverBarSection {
  silverBarRates: HallmarkRateDraft[];
}
interface FineSection {
  fineRates: FineRateDraft[];
}

/**
 * The has line's two milyem while the card is being edited — whole and nullable, for
 * `HallmarkRateDraft`'s reasons.
 * An object around them, like every other section, so a server error keyed `pureGoldRate.buyFineness`
 * lands under its box.
 */
interface PureGoldSection {
  pureGoldRate: { buyFineness: number | null; sellFineness: number | null };
}

/** A note's spread against lira: lira under the market's bid, lira over its ask. */
interface CurrencyRateDraft {
  readonly currency: SettlementUnit;
  buyMargin: number | null;
  sellMargin: number | null;
}
interface CurrencySection {
  currencyRates: CurrencyRateDraft[];
}

/**
 * A section's edit buffer: re-seeded when <i>its own</i> slice of the server answer changes, and only then.
 *
 * <p>Each card saves on its own, and a save reloads the whole answer. Keyed on the slice's content rather
 * than its identity, the buffer of a card that was not saved sees an equal slice and keeps whatever is
 * being typed into it — a reload would otherwise wipe the other cards' unsaved edits. Seeds are
 * cloned, so the answer a reload restores from is never the one being typed into.</p>
 */
function sectionBuffer<T>(seed: () => T): WritableSignal<T> {
  const source = computed(seed, { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) });
  return linkedSignal({ source, computation: (value) => structuredClone(value) });
}

/** What a hallmark's row shows beside its boxes. */
interface HallmarkRow {
  /** The karat, so the `<label for>` pairs stay unique across a sheet of eleven rows. */
  readonly purity: Karat;
  /** "22K (916)" — the hallmark in the name, so the gap a buying milyem takes reads at a glance. */
  readonly name: string;
  /** All three figures already sit at the hallmark, so there is nothing for the row's reset to put back. */
  readonly atDefault: boolean;
}

/**
 * A hallmark card's rows, index-aligned with its form's array. `nameOf` says what a hallmark is called
 * on this card — the karat's own label unless the card knows better.
 */
function hallmarkRows(
  drafts: readonly HallmarkRateDraft[],
  nameOf: (purity: Karat) => string = getKaratLabel,
): HallmarkRow[] {
  return drafts.map((draft) => ({
    purity: draft.purity,
    name: nameOf(draft.purity),
    atDefault: isAtDefault(draft, atHallmark),
  }));
}

/**
 * A hallmark row put back at its hallmark on all three figures — what the counter prices and counts at
 * when the tenant has set nothing, and so what saving it stores: no row at all.
 */
function atHallmark(draft: HallmarkRateDraft): HallmarkRateDraft {
  const mark = getKaratFinenessMark(draft.purity);
  return { ...draft, buyFineness: mark, sellFineness: mark, pureFineness: mark };
}

/** A coin put back at the catalog's has on all three figures — kept, unlike a hallmark row's. */
function atCatalog(draft: CoinRateDraft): CoinRateDraft {
  const has = draft.catalogPureGoldGrams;
  return { ...draft, buyPureGoldGrams: has, sellPureGoldGrams: has, pureGoldGrams: has };
}

/** A note put back at the market's own bid and ask. */
function noSpread(draft: CurrencyRateDraft): CurrencyRateDraft {
  return { ...draft, buyMargin: 0, sellMargin: 0 };
}

/**
 * Whether a row already reads its default on every figure, so its reset has nothing to put back — judged
 * by the very function the reset writes with, so the two cannot drift apart.
 */
function isAtDefault<T extends object>(draft: T, toDefault: (draft: T) => T): boolean {
  const fallback = toDefault(draft);
  return (Object.keys(draft) as (keyof T)[]).every((key) => draft[key] === fallback[key]);
}

/** A copy of `items` with the one at `index` changed — how a row's reset writes back into its sheet. */
function replaceAt<T>(items: readonly T[], index: number, change: (item: T) => T): T[] {
  return items.map((item, at) => (at === index ? change(item) : item));
}

/** A card's row reset: the `index`th row of the sheet's `key` array, put back as `toDefault` says. */
function rowReset<K extends string, T, S extends Record<K, T[]>>(
  sheet: WritableSignal<S>,
  key: K,
  toDefault: (row: T) => T,
): (index: number) => void {
  return (index) =>
    sheet.update((current) => ({ ...current, [key]: replaceAt(current[key], index, toDefault) }));
}

/** A hallmark row off the wire, as the sheet edits it: the three figures in whole milyem. */
function hallmarkDraft(rate: FinenessRateDto): HallmarkRateDraft {
  return {
    purity: rate.purity,
    buyFineness: toMilyem(rate.buyFineness),
    sellFineness: toMilyem(rate.sellFineness),
    pureFineness: toMilyem(rate.pureFineness),
  };
}

/**
 * A hallmark card's rows as the command takes them — gold and silver bars alike, each figure back as the
 * fraction the API carries.
 *
 * <p>Non-null by now: `submit()` marks the tree touched before reading validity, so a cleared required
 * box is an invalid form and never reaches the action. Copied field by field: the form tags each row
 * with its own bookkeeping, and that must not ride out to the server.</p>
 */
function hallmarkRates(drafts: readonly HallmarkRateDraft[]) {
  return drafts.map((r) => ({
    purity: r.purity,
    buyFineness: fromMilyem(r.buyFineness) ?? 0,
    sellFineness: fromMilyem(r.sellFineness) ?? 0,
    pureFineness: fromMilyem(r.pureFineness) ?? 0,
  }));
}

/** What a coin's row shows beside its boxes — its name, and what today's rate makes of it. */
interface CoinRow {
  /** The coin's own id, so the three `<label for>` pairs survive a sheet that gains a coin. */
  readonly id: number;
  readonly name: string;
  readonly buyPrice: string | null;
  readonly sellPrice: string | null;
  /** All three figures already read the catalog's, so there is nothing for the row's reset to put back. */
  readonly atDefault: boolean;
}

/** What a has fiyatı row shows beside its box. */
interface FineRateRow {
  readonly metal: FineMetal;
  readonly currency: DisplayCurrency;
  /** Unique across the six rows, for the `<label for>` pair. */
  readonly id: string;
  /** The market's newest figure for this pair at any age, or `null` when it has never quoted one. */
  readonly feedGramPrice: number | null;
  readonly feedAsOf: string | null;
  /**
   * Where that figure was read, in words: the provider, the feed's own symbol and what the symbol
   * quotes — or how it was derived when the feed quotes no such pair. `null` with no figure.
   */
  readonly feedSource: string | null;
  /** The feed has not moved this pair for longer than a day — the figure is history, not a quote. */
  readonly feedStale: boolean;
  /** When the tenant last set its own figure, or `null` when this pair follows the feed. */
  readonly setAt: string | null;
  /**
   * How far the tenant's figure sits from the market's, as a percentage — `null` when there is nothing
   * to compare, either because the tenant set no figure or the feed has never quoted one.
   */
  readonly deviation: number | null;
}

/**
 * alış ≤ hasa dönüşüm çarpanı ≤ satış — mirrors `SaveValuationSettingsCommandValidator.ForbidLoss`.
 *
 * <p>A buying figure over the çarpan pays for more has than the tenant counts, a selling one under it takes
 * in less: either way every trade on that row loses metal, so the sheet will not save it. The refusal
 * lands on the figure that crossed the line, under its own box, and follows the çarpan as it is typed.</p>
 *
 * <p>No `message`: `ValidationMessage` resolves `validation.{kind}` at display time, so the words follow
 * the language the reader switched to.</p>
 */
function forbidLoss(
  buy: SchemaPath<number | null>,
  pure: SchemaPath<number | null>,
  sell: SchemaPath<number | null>,
): void {
  validate(buy, ({ value, valueOf }) => {
    const b = value();
    const p = valueOf(pure);
    return b !== null && p !== null && b > p ? { kind: 'buyOverPure' } : undefined;
  });

  validate(sell, ({ value, valueOf }) => {
    const s = value();
    const p = valueOf(pure);
    return s !== null && p !== null && s < p ? { kind: 'sellUnderPure' } : undefined;
  });
}

/** One figure: required once touched, and within the {@link BOUNDS} of its card. */
function boundedRules(path: SchemaPath<number | null>, bounds: FigureBounds): void {
  requiredWhenTouched(path);
  atLeast(path, bounds.min);
  atMost(path, bounds.max);
}

/**
 * One row's spread: each of its three figures required and within its card's {@link SPREADS}, and the
 * three in the order that loses no metal — see {@link forbidLoss}. The same rule on every card; only
 * the bounds differ.
 */
function spreadRules(
  buy: SchemaPath<number | null>,
  pure: SchemaPath<number | null>,
  sell: SchemaPath<number | null>,
  bounds: SpreadBounds,
): void {
  boundedRules(buy, bounds.buy);
  boundedRules(sell, bounds.sell);
  boundedRules(pure, bounds.pure);

  forbidLoss(buy, pure, sell);
}

/**
 * The bounds a has fiyatı carries — and deliberately no `required`.
 *
 * <p>`atLeast` and `atMost` pass a `null` through untouched, as Angular's own `min` and `max` do, so
 * an empty box is valid and means "follow the feed". That is the whole of clearing one: there is no
 * second command and no flag.</p>
 */
function gramPriceRules(path: SchemaPath<number | null>): void {
  atLeast(path, BOUNDS.gramPrice.min);
  atMost(path, BOUNDS.gramPrice.max);
}

/**
 * The tenant's own board: what it counts each valuable at, and what it says a gram of fine metal costs.
 *
 * <p><b>Why this screen exists at all.</b> A jeweler takes 22K gold in at around 890‰, not its 916‰
 * hallmark, and sells on above what it paid. Until these are set every figure falls back to the
 * hallmark, which is a tenant buying and selling metal at exactly what it is worth — correct
 * arithmetic, and no margin.</p>
 *
 * <p><b>Milyem is typed whole, as the jeweler says it</b> — 890, not 0,89 — and every milyem box on the
 * sheet (gold, the silver bar, the has line) edits that figure. Only a coin's has grams and a note's spread are
 * not milyem and stay as they were. See {@link MIN_MILYEM}.</p>
 *
 * <p><b>The sections answer different questions.</b></p>
 * <ul>
 *   <li><b>Altın.</b> One row per ayar, gram altın being the 24K one. Alış and satış are prices —
 *   multiplied by the day's has altın gram rate they are the lira the counter quotes. The hasa dönüşüm
 *   çarpanı is what the metal <i>is</i>: it decides the drawer's has total and a fiş's profit, and
 *   nothing else. A tenant buying 22K at 890 and counting it at 916 has written 26 milyem of profit the
 *   moment the metal crossed the counter. The counter hands out 24K alone, so a satış on another ayar
 *   is only what a price screen shows beside the alış.</li>
 *   <li><b>Sarrafiye.</b> The same three figures under the same three names, counted per piece rather
 *   than per gram — a çeyrek bought at 1,585 and counted at 1,605. One sheet with gold because the
 *   jeweler sets them in one sitting and reads them as one board.</li>
 *   <li><b>Gümüş külçe.</b> The same three figures, priced the same way — milyem × the live has rate
 *   of silver — except that all three may pass 1000: a stamped bar is worth more than its metal, and
 *   the satış milyemi is where the tenant charges for that.</li>
 *   <li><b>Has altın.</b> The has line of the price boards — the live has rate × the tenant's own alış and
 *   satış milyem, 1000 and 1000 when it has set nothing. Nothing at the counter is sold as has, so it prices only
 *   the boards.</li>
 *   <li><b>Has fiyatı.</b> Not a çarpan at all, and not a price either: prices always come off the
 *   live feed. It is the owner's fixed yardstick for the day — a fiş's has equivalent, its profit and
 *   the drawer's has value are counted at it; leave it empty and those follow the feed too.</li>
 * </ul>
 *
 * <p><b>No row may be set to lose metal:</b> alış ≤ hasa dönüşüm çarpanı ≤ satış on every row, and gold
 * never counted over its mark — see {@link forbidLoss}. A one-off concession belongs on the fiş.</p>
 *
 * <p><b>Every row can go back to its default</b> — the figure the counter uses with nothing set. The
 * next Kaydet stores that as no row at all, except a coin's, which is kept at the catalog figure the
 * owner chose (see `SaveValuationSettingsCommand`).</p>
 *
 * <p><b>Each section saves on its own</b>, sending only its own rows — the command leaves a section it
 * was not sent alone. A row's three figures still land together, which is the unit a spread is.</p>
 */
@Component({
  selector: 'app-valuation-settings',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    GuideDrawer,
    InputNumber,
    LoadError,
    Message,
    NgTemplateOutlet,
    PageHeader,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
    Tooltip,
  ],
  templateUrl: './valuation-settings.html',
})
export class ValuationSettings {
  private readonly api = inject(ValuationSettingsService);
  private readonly exchangeRates = inject(ExchangeRatesService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  protected readonly stickyFooter = STICKY_CARD_FOOTER;

  // For each box's decimals. The bounds beside them are the schema's to refuse by and are never
  // handed to a box, which would move a typed figure to them — see `BOUNDS`.
  protected readonly bounds = BOUNDS;
  protected readonly deviationWarningPercent = DEVIATION_WARNING_PERCENT;

  // Toast suppressed: the template draws this failure inline with its own retry, and without it the
  // same failure would reach the jeweler twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getValuationSettings(suppressErrors()),
  });

  private readonly saved = valueOr<ValuationSettingsDto, null>(this.resource, null);

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  private readonly goldSheet = sectionBuffer<GoldSection>(() => ({
    goldRates: (this.saved()?.goldRates ?? []).map(hallmarkDraft),
  }));
  private readonly coinSheet = sectionBuffer<CoinSection>(() => ({
    coinRates: this.saved()?.coinRates ?? [],
  }));
  private readonly silverBarSheet = sectionBuffer<SilverBarSection>(() => ({
    silverBarRates: (this.saved()?.silverBarRates ?? []).map(hallmarkDraft),
  }));
  // The tenant's own figure only: the feed's figures ride the same rows and move by the minute, and a
  // buffer keyed on them would re-seed — and drop an edit — every time the page reloaded.
  private readonly fineSheet = sectionBuffer<FineSection>(() => ({
    fineRates: (this.saved()?.fineRates ?? []).map(({ metal, currency, gramPrice }) => ({
      metal,
      currency,
      gramPrice,
    })),
  }));
  private readonly pureGoldSheet = sectionBuffer<PureGoldSection>(() => {
    const rate = this.saved()?.pureGoldRate;

    return {
      pureGoldRate: rate
        ? { buyFineness: toMilyem(rate.buyFineness), sellFineness: toMilyem(rate.sellFineness) }
        : PURE_GOLD_DEFAULT,
    };
  });
  private readonly currencySheet = sectionBuffer<CurrencySection>(() => ({
    currencyRates: this.saved()?.currencyRates ?? [],
  }));

  /**
   * Whether the tenant trades notes at a spread of its own. Only a lira tenant does — a dollar or euro tenant
   * converts every note at the plain rate — and the server sends such a tenant no rows, so its sheet has no
   * spread card that would save figures the counter never charges.
   */
  protected readonly tradesNotes = computed(() => this.currencySheet().currencyRates.length > 0);

  protected readonly goldForm = form(
    this.goldSheet,
    (path) =>
      applyEach(path.goldRates, (rate) => {
        spreadRules(rate.buyFineness, rate.pureFineness, rate.sellFineness, SPREADS.gold);

        // Gold taken in goes to a refinery, which pays for the gold in it and not a milyem more: a
        // çarpan over the mark books has that will never be paid for. The silver bar is exempt — it
        // trades above its metal.
        validate(rate.pureFineness, ({ value, valueOf }) => {
          const pure = value();
          const mark = getKaratFinenessMark(valueOf(rate.purity));
          return pure !== null && pure > mark ? { kind: 'pureOverHallmark', mark } : undefined;
        });
      }),
    {
      submission: {
        action: (field) =>
          this.save(field, { goldRates: hallmarkRates(this.goldSheet().goldRates) }),
      },
    },
  );

  protected readonly coinForm = form(
    this.coinSheet,
    (path) =>
      applyEach(path.coinRates, (rate) =>
        spreadRules(
          rate.buyPureGoldGrams,
          rate.pureGoldGrams,
          rate.sellPureGoldGrams,
          SPREADS.coin,
        ),
      ),
    {
      submission: {
        // Non-null for `hallmarkRates`' reason.
        action: (field) =>
          this.save(field, {
            coinRates: this.coinSheet().coinRates.map((r) => ({
              goldCoinId: r.goldCoinId,
              buyPureGoldGrams: r.buyPureGoldGrams ?? 0,
              sellPureGoldGrams: r.sellPureGoldGrams ?? 0,
              pureGoldGrams: r.pureGoldGrams ?? 0,
            })),
          }),
      },
    },
  );

  protected readonly silverBarForm = form(
    this.silverBarSheet,
    (path) =>
      applyEach(path.silverBarRates, (rate) =>
        spreadRules(rate.buyFineness, rate.pureFineness, rate.sellFineness, SPREADS.silverBar),
      ),
    {
      submission: {
        action: (field) =>
          this.save(field, {
            silverBarRates: hallmarkRates(this.silverBarSheet().silverBarRates),
          }),
      },
    },
  );

  // The has line of the tenant's price boards: the live has rate × these two milyem. Saved on its own; the
  // other cards leave it out, which the command reads as "leave it as it is".
  protected readonly pureGoldForm = form(
    this.pureGoldSheet,
    (path) => {
      boundedRules(path.pureGoldRate.buyFineness, BOUNDS.pureGoldBuy);
      boundedRules(path.pureGoldRate.sellFineness, BOUNDS.pureGoldSell);
    },
    {
      submission: {
        // Non-null for `hallmarkRates`' reason.
        action: (field) => {
          const { buyFineness, sellFineness } = this.pureGoldSheet().pureGoldRate;
          return this.save(field, {
            pureGoldRate: {
              buyFineness: fromMilyem(buyFineness) ?? 0,
              sellFineness: fromMilyem(sellFineness) ?? 0,
            },
          });
        },
      },
    },
  );

  // A has fiyatı is the one box where null goes out as null: it is what "follow the feed" means.
  protected readonly fineForm = form(
    this.fineSheet,
    (path) => applyEach(path.fineRates, (rate) => gramPriceRules(rate.gramPrice)),
    {
      submission: {
        // Copied field by field like the other cards — see `hallmarkRates`.
        action: (field) =>
          this.save(field, {
            fineRates: this.fineSheet().fineRates.map(({ metal, currency, gramPrice }) => ({
              metal,
              currency,
              gramPrice,
            })),
          }),
      },
    },
  );

  // Dollars and euros against lira: the counter buys at the market's bid less this, sells at its ask plus
  // this, and a price screen shows the same two figures. A cleared box is held back rather than saved as
  // zero — zero is a real answer ("the market's own side"), and it should be typed, not fallen into.
  protected readonly currencyForm = form(
    this.currencySheet,
    (path) =>
      applyEach(path.currencyRates, (rate) => {
        boundedRules(rate.buyMargin, BOUNDS.currency);
        boundedRules(rate.sellMargin, BOUNDS.currency);
      }),
    {
      submission: {
        action: (field) =>
          this.save(field, {
            currencyRates: this.currencySheet().currencyRates.map(
              ({ currency, buyMargin, sellMargin }) => ({
                currency,
                buyMargin: buyMargin ?? 0,
                sellMargin: sellMargin ?? 0,
              }),
            ),
          }),
      },
    },
  );

  /**
   * Each note's market kur, for the spread preview. Errors go quiet like the coin preview's: a tenant can set a
   * spread with the feed down.
   */
  private readonly cashRates = rxResource({
    // The server's list, not the edit buffer: typing a spread must not refetch the kur on every key. No
    // notes is nothing to fetch, and the resource stays idle.
    params: () => {
      const currencies = (this.saved()?.currencyRates ?? []).map(({ currency }) => currency);
      return currencies.length === 0 ? undefined : currencies;
    },
    stream: ({ params }) =>
      forkJoin(
        params.map((currency) =>
          this.exchangeRates.getCashRate({ Currency: currency }).pipe(
            // Caught per call, not around the `forkJoin`: one note's feed failing must not blank the
            // other note's already-fetched rate.
            catchError(() => of(null)),
          ),
        ),
      ).pipe(map((rates) => rates.filter((rate): rate is CashRateDto => rate !== null))),
  });

  private readonly cashRateList = valueOr(this.cashRates, [] as CashRateDto[]);

  /**
   * One row per note, index-aligned with `currencyForm.currencyRates`: the kur the counter will charge at the
   * spread being typed — market bid less the buy spread, ask plus the sell spread.
   */
  protected readonly currencyRows = computed<CurrencyRow[]>(() => {
    const rates = this.cashRateList();
    // A kur's own places, as the counter prints one — the four the spread is typed to.
    const kur = (value: number): string => formatRate(value, this.locale, 'TRY');

    return this.currencySheet().currencyRates.map((draft) => {
      const market = rates.find((rate) => rate.currency === draft.currency);
      const bid = market?.bid ?? null;
      const ask = market?.ask ?? null;

      return {
        buyKur: bid === null ? null : kur(bid - (draft.buyMargin ?? 0)),
        sellKur: ask === null ? null : kur(ask + (draft.sellMargin ?? 0)),
        atDefault: isAtDefault(draft, noSpread),
      };
    });
  });

  /**
   * One row per gold karat, index-aligned with `goldForm.goldRates`. Gram altın is not a card of its own:
   * it is the 24K row, and the only one the counter hands out — so it is the one with a name.
   */
  protected readonly goldRows = computed(() =>
    hallmarkRows(this.goldSheet().goldRates, (purity) =>
      purity === GRAM_GOLD_KARAT
        ? this.t('valuationSettings.gramGoldRow', { karat: getKaratLabel(purity) })
        : getKaratLabel(purity),
    ),
  );

  /**
   * The feed's live has altın gram rate — the bid, which is what `ValuationService` prices from — for
   * the price preview under each coin.
   *
   * <p>Its own read rather than a shared one: `LookupData` owns what a session loads once, and a rate
   * is the opposite of that. It quotes in the tenant's own currency, so a tenant keeping its books in
   * euro reads euro prices rather than a lira figure it would have to convert in its head.</p>
   *
   * <p>Errors are left to the interceptor, and the preview simply goes quiet: a tenant can set its
   * figures perfectly well with the feed down, and a second error panel here would say the sheet
   * failed to load when it did not.</p>
   */
  private readonly quote = rxResource({
    params: (): GetMetalGramRateParams => ({
      Unit: SettlementUnit.PureGoldGram,
      Currency: this.lookup.preferredCurrency(),
    }),
    stream: ({ params }) => this.exchangeRates.getMetalGramRate(params),
  });

  private readonly quoted = valueOr(this.quote, null);

  /**
   * What a figure in has grams costs at today's has rate, in the tenant's own currency — or `null` while the
   * feed has nothing, when the previews simply go quiet.
   *
   * <p>The feed's live figure and never the tenant's has fiyatı: that one counts has, it does not price
   * anything — `ValuationService` quotes a coin and the has line off the feed alone.</p>
   */
  private readonly priceOf = computed(() => {
    const rate = this.quoted()?.gramRate ?? null;
    const currency = this.lookup.preferredCurrency();

    return (figure: number | null): string | null =>
      rate !== null && figure !== null ? formatMoney(figure * rate, this.locale, currency) : null;
  });

  /**
   * One row per coin, index-aligned with `coinForm.coinRates`.
   *
   * <p>The price preview reads the edit buffer rather than the server's answer, so it follows the
   * figure being typed instead of the one last saved — which is the whole point of showing it: the
   * jeweler sees the money the counter will quote before pressing Kaydet.</p>
   */
  protected readonly coinRows = computed<CoinRow[]>(() => {
    const price = this.priceOf();

    return this.coinSheet().coinRates.map((draft) => ({
      id: draft.goldCoinId,
      name: this.t(`goldCoin.${draft.code}`),
      buyPrice: price(draft.buyPureGoldGrams),
      sellPrice: price(draft.sellPureGoldGrams),
      atDefault: isAtDefault(draft, atCatalog),
    }));
  });

  /** The has line as the board will quote it, at the figures being typed. */
  protected readonly pureGoldRow = computed(() => {
    const price = this.priceOf();
    const rate = this.pureGoldSheet().pureGoldRate;

    return {
      buyPrice: price(fromMilyem(rate.buyFineness)),
      sellPrice: price(fromMilyem(rate.sellFineness)),
      atDefault: isAtDefault(rate, () => PURE_GOLD_DEFAULT),
    };
  });

  /** One row per silver-bar hallmark, index-aligned with `silverBarForm.silverBarRates`. */
  protected readonly silverBarRows = computed(() =>
    hallmarkRows(this.silverBarSheet().silverBarRates),
  );

  /**
   * One row per metal-and-money pair, index-aligned with `fineForm.fineRates`.
   *
   * <p>The feed's own figures come off the server answer rather than the edit buffer: they are not the
   * tenant's to change, and a drift measured against a number the jeweler had just retyped would measure
   * nothing. The drift itself reads the buffer, so it moves while the figure is being typed.</p>
   */
  protected readonly fineRateRows = computed<FineRateRow[]>(() => {
    const server = this.saved()?.fineRates ?? [];

    return this.fineSheet().fineRates.map((draft, index) => {
      const answer = server[index];
      const feedGramPrice = answer?.feedGramPrice ?? null;

      return {
        metal: draft.metal,
        currency: draft.currency,
        id: `${draft.metal}-${draft.currency}`,
        feedGramPrice,
        feedAsOf: answer?.feedAsOf ?? null,
        feedSource:
          feedGramPrice === null ? null : this.feedSource(answer?.feedProvider, answer?.feedSymbol),
        feedStale:
          answer?.feedAsOf != null && Date.now() - Date.parse(answer.feedAsOf) > STALE_FEED_MS,
        setAt: answer?.setAt ?? null,
        deviation:
          draft.gramPrice === null ? null : deviationPercent(feedGramPrice, draft.gramPrice),
      };
    });
  });

  /**
   * "Harem Altın · GUMUSD ÷ EURUSD — …": which feed, which of its symbols, and what that symbol quotes.
   *
   * <p>A symbol this screen has no sentence for still prints as itself rather than disappearing: an
   * unexplained name is more use to a jeweler asking "where did this number come from" than silence.</p>
   */
  private feedSource(
    provider: Provider | null | undefined,
    symbol: string | null | undefined,
  ): string {
    const from = provider ? this.t(`rateProvider.${provider}`) : '';
    if (!symbol) {
      // Rows written before the column existed carry no symbol. Saying so is the honest answer to
      // "where did this come from" — the provider alone reads as though it were the whole story.
      const unknown = this.t('valuationSettings.feedSymbol.unrecorded');
      return from ? `${from} / ${unknown}` : unknown;
    }

    const known = KNOWN_FEED_SYMBOLS.has(symbol);
    const what = known
      ? this.t(`valuationSettings.feedSymbol.${symbol.replace('/', '_')}`)
      : this.t('valuationSettings.feedSymbol.other', { symbol });

    return from ? `${from} / ${what}` : what;
  }

  /** Clears one pair's has fiyatı, which is how the tenant hands it back to the feed. */
  protected clearFineRate(index: number): void {
    this.fineSheet.update((sheet) => ({
      fineRates: replaceAt(sheet.fineRates, index, (rate) => ({ ...rate, gramPrice: null })),
    }));
  }

  /*
   * Each row's "back to the default": the figure the counter uses when the tenant has set nothing — the
   * hallmark for gold and the silver bar, the catalog's has for a coin, the has itself for the has line and no
   * spread for a note. It only fills the boxes; Kaydet still saves, as with anything typed. Functions
   * in fields rather than methods, because the template hands them to a shared button by reference.
   */
  protected readonly resetGold = rowReset(this.goldSheet, 'goldRates', atHallmark);

  protected readonly resetSilverBar = rowReset(this.silverBarSheet, 'silverBarRates', atHallmark);

  protected readonly resetCoin = rowReset(this.coinSheet, 'coinRates', atCatalog);

  protected readonly resetPureGold = (): void =>
    this.pureGoldSheet.set({ pureGoldRate: { ...PURE_GOLD_DEFAULT } });

  protected readonly resetCurrency = rowReset(this.currencySheet, 'currencyRates', noSpread);

  /**
   * Saves one section: its own rows, and empty lists for the others, which the command leaves alone.
   *
   * <p>`submitToApi` rather than a bare call: the server names the row and the field it refused
   * (`goldRates[3].pureFineness`), and this is what puts that message under the box that has to change
   * instead of flattening the section into one toast.</p>
   */
  private async save<T>(field: FieldTree<T>, part: Partial<SaveValuationSettingsCommand>) {
    const failure = await submitToApi(field, (options) =>
      // No `pureGoldRate` unless this is the has card: left out, the command leaves the has line alone.
      this.api.saveValuationSettings(
        {
          goldRates: [],
          coinRates: [],
          silverBarRates: [],
          fineRates: [],
          currencyRates: [],
          ...part,
        },
        options,
      ),
    );
    if (failure) return failure;

    this.toast.success(this.t('valuationSettings.saved'));
    this.reload();
    return undefined;
  }

  /** Asks the server again — after a save, and for the load error's retry. */
  protected reload(): void {
    this.resource.reload();
  }
}

/** What a note row shows under its name. */
interface CurrencyRow {
  readonly buyKur: string | null;
  readonly sellKur: string | null;
  /** No spread on either side already, so there is nothing for the row's reset to put back. */
  readonly atDefault: boolean;
}
