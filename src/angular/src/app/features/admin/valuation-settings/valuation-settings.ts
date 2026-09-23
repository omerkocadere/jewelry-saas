import { DatePipe, formatDate } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  applyEach,
  form,
  max,
  min,
  validate,
  type FieldTree,
  type SchemaPath,
} from '@angular/forms/signals';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type {
  DisplayCurrency,
  GetMetalGramRateParams,
  Karat,
  ValuationSettingsDto,
} from '@core/api/models';
import { FineMetal, SettlementUnit } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { MAX_MONEY_AMOUNT } from '@core/constants/money.constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import {
  DEVIATION_WARNING_PERCENT,
  deviationPercent,
  formatMoney,
  SettlementPipe,
} from '@shared/money';
import { GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { getKaratFinenessMark, getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

/**
 * The smallest and largest milyem a scrap box can hold, mirroring
 * `SaveValuationSettingsCommandValidator`.
 *
 * <p>The server refuses `<= 0` and `> 1` and keeps four decimals. The floor is one ten-thousandth
 * rather than a bare "above zero" because that is the smallest positive figure a four-decimal box
 * can produce; a fineness of nothing would pay a customer nothing for their gold.</p>
 */
const MIN_FINENESS = 0.0001;
const MAX_FINENESS = 1;

/**
 * The ceiling a bullion çarpan may reach, mirroring `ValidationLimits.MaxFineConversion`.
 *
 * <p><b>Above 1, and it is the only box on this sheet that may be.</b> A stamped bar changes hands above
 * its metal content, so a shop that counts a gram altın at 1,002 is right — and a ceiling of 1 would
 * refuse the whole reason the row exists. Two is a digit-slip guard rather than a market view: no bar
 * trades at twice its weight in has.</p>
 */
const MAX_BAR_CONVERSION = 2;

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

/**
 * One hallmark's three milyem while the sheet is being edited.
 *
 * <p>Nullable where `ScrapRateDto` is not: `p-inputnumber` reports a cleared box as `null`, and a
 * model that could not hold one would take an empty field as a zero and send it. Null is what
 * `requiredWhenTouched` refuses, which is the honest place for "a fineness of nothing" to stop.</p>
 */
interface ScrapRateDraft {
  readonly purity: Karat;
  buyFineness: number | null;
  sellFineness: number | null;
  pureFineness: number | null;
}

/** One coin's three figures while the sheet is being edited. Nullable for `ScrapRateDraft`'s reason. */
interface CoinRateDraft {
  readonly goldCoinId: number;
  readonly code: string;
  buyPureGoldGrams: number | null;
  sellPureGoldGrams: number | null;
  pureGoldGrams: number | null;
}

/** One bar hallmark's çarpan while the sheet is being edited. Nullable for `ScrapRateDraft`'s reason. */
interface BarRateDraft {
  readonly purity: Karat;
  pureFineness: number | null;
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

/**
 * The form model. An object around the arrays rather than the arrays themselves, because the server keys
 * its field errors `scrapRates[0].buyFineness` and {@link submitToApi} walks that path from the root.
 */
interface BoardSheet {
  scrapRates: ScrapRateDraft[];
  coinRates: CoinRateDraft[];
  barRates: BarRateDraft[];
  fineRates: FineRateDraft[];
}

/** What a hallmark's row shows beside its boxes. */
interface HallmarkRow {
  /** The karat, so the `<label for>` pairs stay unique across a sheet of eleven rows. */
  readonly purity: Karat;
  /** "22K (916)" — the hallmark in the name, so the gap a buying milyem takes reads at a glance. */
  readonly name: string;
}

/** What a coin's row shows beside its boxes — its name, and what today's rate makes of it. */
interface CoinRow {
  /** The coin's own id, so the three `<label for>` pairs survive a sheet that gains a coin. */
  readonly id: number;
  readonly name: string;
  readonly buyPrice: string | null;
  readonly sellPrice: string | null;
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
  /** When the shop last set its own figure, or `null` when this pair follows the feed. */
  readonly setAt: string | null;
  /**
   * How far the shop's figure sits from the market's, as a percentage — `null` when there is nothing
   * to compare, either because the shop set no figure or the feed has never quoted one.
   */
  readonly deviation: number | null;
}

/**
 * The two has altın figures this sheet's çarpanlar meet, and they are deliberately not the same one.
 *
 * <ul>
 *   <li><b>Price</b> — always the feed's live has altın <i>alış</i> (bid), as `ValuationService`
 *   quotes it at the counter. A shop's own has fiyatı never reaches a price: trading at the live
 *   market is the product.</li>
 *   <li><b>Has count</b> — a fiş's has total, its profit and the drawer's has value, which `Valuer`
 *   measures at the shop's own has fiyatı when it has one. It is the owner's fixed yardstick for the
 *   day, so the evening's "how much has did we turn" does not move with the market.</li>
 * </ul>
 */
interface RateSources {
  /** The live quote prices are made from, or `null` while the feed is silent. */
  readonly feed: { readonly price: string; readonly provider: string } | null;
  /** The shop's has fiyatı the day is counted in, or `null` when that too follows the feed. */
  readonly shop: {
    readonly price: string;
    /** " · 21.09.2026 19:40" for a saved figure, empty for one still being typed. */
    readonly since: string;
  } | null;
}

/** The bounds a single scrap milyem carries. One function for the three, because they are one rule. */
function finenessRules(path: SchemaPath<number | null>): void {
  requiredWhenTouched(path);
  min(path, MIN_FINENESS);
  max(path, MAX_FINENESS);
}

/** The bounds a single sarrafiye figure carries. One function for the three, because they are one rule. */
function coinFigureRules(path: SchemaPath<number | null>): void {
  requiredWhenTouched(path);
  min(path, MIN_COIN_FIGURE);
  max(path, MAX_COIN_FIGURE);
}

/**
 * The bounds a has fiyatı carries — and deliberately no `required`.
 *
 * <p>`min` and `max` pass a `null` through untouched (Angular's own validators return early on it), so
 * an empty box is valid and means "follow the feed". That is the whole of clearing one: there is no
 * second command and no flag.</p>
 */
function gramPriceRules(path: SchemaPath<number | null>): void {
  min(path, MIN_FINENESS);
  max(path, MAX_MONEY_AMOUNT);
}

/**
 * The shop's own board: what it counts each valuable at, and what it says a gram of fine metal costs.
 *
 * <p><b>Why this screen exists at all.</b> A jeweler takes 22K scrap in at around 890‰, not its 916‰
 * hallmark, and sells it on above what it paid. Until these are set every figure falls back to the
 * hallmark, which is a shop buying and selling metal at exactly what it is worth — correct
 * arithmetic, and no margin.</p>
 *
 * <p><b>Four sections, and they answer different questions.</b></p>
 * <ul>
 *   <li><b>Hurda.</b> Alış and satış are prices — multiplied by the day's has altın gram rate they are
 *   the lira the counter quotes. The hasa dönüşüm çarpanı is what the metal <i>is</i>: it decides the
 *   drawer's has total and a fiş's profit, and nothing else. A shop buying 22K at 0,890 and counting it
 *   at 0,916 has written 26 milyem of profit the moment the metal crossed the counter.</li>
 *   <li><b>Sarrafiye.</b> The same three figures under the same three names, counted per piece rather
 *   than per gram — a çeyrek bought at 1,585 and counted at 1,605. One sheet with scrap because the
 *   jeweler sets them in one sitting and reads them as one board. The one rule scrap does not share:
 *   a coin's alış may not pass its satış (see `SaveValuationSettingsCommandValidator`).</li>
 *   <li><b>Külçe.</b> One figure, because a bar's two prices are published — the market quotes one at
 *   each hallmark it trades. What is left to decide is what the shop counts it as, and a stamped bar
 *   is worth more than its metal, which is why it may pass 1.</li>
 *   <li><b>Has fiyatı.</b> Not a çarpan at all, and not a price either: prices always come off the
 *   live feed. It is the owner's fixed yardstick for the day — a fiş's has equivalent, its profit and
 *   the drawer's has value are counted at it; leave it empty and those follow the feed too.</li>
 * </ul>
 *
 * <p>The whole sheet saves at once, in one command. These numbers are a spread, and landing half an
 * edit leaves the shop trading on a pair nobody chose.</p>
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
    PageHeader,
    SettlementPipe,
    SIGNAL_FORM,
    Skeleton,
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

  // The spinners answer to the same bounds the schema validates against, so a box cannot reach a
  // value the sheet would then refuse to save.
  protected readonly minFineness = MIN_FINENESS;
  protected readonly maxFineness = MAX_FINENESS;
  protected readonly minCoinFigure = MIN_COIN_FIGURE;
  protected readonly maxCoinFigure = MAX_COIN_FIGURE;
  protected readonly maxBarConversion = MAX_BAR_CONVERSION;
  protected readonly maxGramPrice = MAX_MONEY_AMOUNT;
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

  /**
   * The edit buffer, re-seeded whenever the server answer changes — which is what makes "vazgeç" a
   * plain `reload()`. Rows are copied rather than shared, so the answer a reload restores from is
   * never the one being typed into.
   */
  private readonly sheet = linkedSignal<BoardSheet>(() => ({
    scrapRates: (this.saved()?.scrapRates ?? []).map((rate) => ({ ...rate })),
    coinRates: (this.saved()?.coinRates ?? []).map((rate) => ({ ...rate })),
    barRates: (this.saved()?.barRates ?? []).map((rate) => ({ ...rate })),
    fineRates: (this.saved()?.fineRates ?? []).map((rate) => ({
      metal: rate.metal,
      currency: rate.currency,
      gramPrice: rate.gramPrice,
    })),
  }));

  protected readonly sheetForm = form(
    this.sheet,
    (path) => {
      // No ordering rule between the three scrap figures, deliberately — the server has none either.
      // Buying above the hallmark to win a customer, or selling below it to clear stock, is a
      // commercial decision the software has no business refusing; `countsOverHallmark` says so out
      // loud instead.
      applyEach(path.scrapRates, (rate) => {
        finenessRules(rate.buyFineness);
        finenessRules(rate.sellFineness);
        finenessRules(rate.pureFineness);
      });

      applyEach(path.coinRates, (rate) => {
        coinFigureRules(rate.buyPureGoldGrams);
        coinFigureRules(rate.sellPureGoldGrams);
        coinFigureRules(rate.pureGoldGrams);

        // Mirrors the server's one ordering rule, which scrap does not have. Buying a piece for more
        // has than it is sold for loses metal on every round trip of the same coin, with nothing on
        // screen saying why the drawer keeps shrinking. The hasa dönüşüm çarpanı is deliberately
        // unbounded against the other two: sitting above the alış is the ordinary case, and that gap
        // is the profit.
        //
        // No `message` here: `ValidationMessage` resolves `validation.coinBuyOverSell` at display
        // time, so the sentence follows the language the reader switched to rather than the one the
        // form was built in.
        validate(rate.buyPureGoldGrams, ({ value, valueOf }) => {
          const buy = value();
          const sell = valueOf(rate.sellPureGoldGrams);

          return buy !== null && sell !== null && buy > sell
            ? { kind: 'coinBuyOverSell' }
            : undefined;
        });
      });

      applyEach(path.barRates, (rate) => {
        requiredWhenTouched(rate.pureFineness);
        min(rate.pureFineness, MIN_FINENESS);
        max(rate.pureFineness, MAX_BAR_CONVERSION);
      });

      applyEach(path.fineRates, (rate) => gramPriceRules(rate.gramPrice));
    },
    { submission: { action: (field) => this.send(field) } },
  );

  /** One row per scrap hallmark, index-aligned with `sheetForm.scrapRates`. */
  protected readonly scrapRows = computed<HallmarkRow[]>(() =>
    this.sheet().scrapRates.map((draft) => ({
      purity: draft.purity,
      name: getKaratLabel(draft.purity),
    })),
  );

  /**
   * The feed's live has altın gram rate — the bid, which is what `ValuationService` prices from — for
   * the "which figure is in force" box and the price preview under each coin.
   *
   * <p>Its own read rather than a shared one: `LookupData` owns what a session loads once, and a rate
   * is the opposite of that. It quotes in the tenant's own currency, so a shop keeping its books in
   * euro reads euro prices rather than a lira figure it would have to convert in its head.</p>
   *
   * <p>Errors are left to the interceptor, and the preview simply goes quiet: a shop can set its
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
   * Which has altın figure prices the counter and which one counts the day's has, in words the info
   * box prints — see {@link RateSources}.
   *
   * <p>`undefined` while the feed is still being asked, so the box never flashes "the feed is silent"
   * on a page that has simply not heard back yet. The shop half reads the edit buffer, so it follows a
   * has fiyatı as it is typed.</p>
   */
  protected readonly rateSources = computed<RateSources | undefined>(() => {
    if (this.quote.isLoading()) return undefined;

    const currency = this.lookup.preferredCurrency();
    const quoted = this.quoted();
    const isGold = (rate: { metal: FineMetal; currency: DisplayCurrency }) =>
      rate.metal === FineMetal.Gold && rate.currency === currency;

    const feed =
      quoted?.gramRate != null && quoted.gramRate > 0
        ? {
            price: formatMoney(quoted.gramRate, this.locale, currency),
            provider: quoted.provider ? this.t(`rateProvider.${quoted.provider}`) : '',
          }
        : null;

    const typed = this.sheet().fineRates.find(isGold)?.gramPrice ?? null;
    const saved = this.saved()?.fineRates.find(isGold);
    // Only a saved figure has a date; one still being typed counts nothing yet.
    const setAt = saved?.gramPrice === typed ? saved?.setAt : null;

    const shop =
      typed !== null && typed > 0
        ? {
            price: formatMoney(typed, this.locale, currency),
            since: setAt ? ` · ${formatDate(setAt, 'dd.MM.yyyy HH:mm', this.locale)}` : '',
          }
        : null;

    return { feed, shop };
  });

  /**
   * One row per coin, index-aligned with `sheetForm.coinRates`.
   *
   * <p>The price preview reads the edit buffer rather than the server's answer, so it follows the
   * figure being typed instead of the one last saved — which is the whole point of showing it: the
   * jeweler sees the money the counter will quote before pressing Kaydet.</p>
   */
  protected readonly coinRows = computed<CoinRow[]>(() => {
    // The feed's live figure and never the shop's has fiyatı: that one counts has, it does not price
    // anything — `ValuationService` quotes a coin off the feed alone.
    const rate = this.quoted()?.gramRate ?? null;
    const currency = this.lookup.preferredCurrency();

    const price = (figure: number | null): string | null =>
      rate !== null && figure !== null ? formatMoney(figure * rate, this.locale, currency) : null;

    return this.sheet().coinRates.map((draft) => ({
      id: draft.goldCoinId,
      name: this.t(`goldCoin.${draft.code}`),
      buyPrice: price(draft.buyPureGoldGrams),
      sellPrice: price(draft.sellPureGoldGrams),
    }));
  });

  /** One row per bar hallmark, index-aligned with `sheetForm.barRates`. */
  protected readonly barRows = computed<HallmarkRow[]>(() =>
    this.sheet().barRates.map((draft) => ({
      purity: draft.purity,
      name: getKaratLabel(draft.purity),
    })),
  );

  /**
   * One row per metal-and-money pair, index-aligned with `sheetForm.fineRates`.
   *
   * <p>The feed's own figures come off the server answer rather than the edit buffer: they are not the
   * shop's to change, and a drift measured against a number the jeweler had just retyped would measure
   * nothing. The drift itself reads the buffer, so it moves while the figure is being typed.</p>
   */
  protected readonly fineRateRows = computed<FineRateRow[]>(() => {
    const server = this.saved()?.fineRates ?? [];

    return this.sheet().fineRates.map((draft, index) => {
      const answer = server[index];
      const feedGramPrice = answer?.feedGramPrice ?? null;

      return {
        metal: draft.metal,
        currency: draft.currency,
        id: `${draft.metal}-${draft.currency}`,
        feedGramPrice,
        feedAsOf: answer?.feedAsOf ?? null,
        setAt: answer?.setAt ?? null,
        deviation:
          draft.gramPrice === null ? null : deviationPercent(feedGramPrice, draft.gramPrice),
      };
    });
  });

  /**
   * Hallmarks whose hasa dönüşüm çarpanı counts more gold than the mark contains.
   *
   * <p><b>A warning, never a block.</b> An assay can genuinely read a point over the mark, and the
   * server refuses nothing but a fineness outside 0–1. What the shop must not be is silent about it:
   * the çarpan is what a fiş's profit and the drawer's has total are made of, so counting 22K at
   * 0,930 writes 14 milyem of profit on every gram bought and puts gold in the drawer total that no
   * refinery will ever pay for.</p>
   *
   * <p><b>Scrap only.</b> A bar over its hallmark is the ordinary case — the premium the market pays
   * for a certified piece — so warning about it would cry wolf on the one section where the figure is
   * meant to sit above the mark.</p>
   *
   * <p>Buying or selling over the mark needs no warning either: those are prices, and the fiş already
   * shows what they cost against the çarpan.</p>
   *
   * <p>Live off the edit buffer, so it appears while the figure is being typed rather than after a
   * save.</p>
   */
  protected readonly countsOverHallmark = computed(() =>
    this.sheet()
      .scrapRates.filter(
        (rate) =>
          rate.pureFineness !== null &&
          Math.round(rate.pureFineness * 1000) > getKaratFinenessMark(rate.purity),
      )
      .map((rate) => getKaratLabel(rate.purity))
      .join(', '),
  );

  /** Clears one pair's has fiyatı, which is how the shop hands it back to the feed. */
  protected clearFineRate(index: number): void {
    this.sheet.update((sheet) => ({
      ...sheet,
      fineRates: sheet.fineRates.map((rate, at) =>
        at === index ? { ...rate, gramPrice: null } : rate,
      ),
    }));
  }

  /**
   * Sends the sheet as it stands.
   *
   * <p>`submitToApi` rather than a bare call: the server names the row and the field it refused
   * (`scrapRates[3].pureFineness`), and this is what puts that message under the box that has to
   * change instead of flattening eleven rows into one toast.</p>
   */
  private async send(field: FieldTree<BoardSheet>) {
    const sheet = this.sheet();

    // Non-null by the time the action runs on everything but a has fiyatı: `submit()` marks the tree
    // touched before reading validity, so a cleared required box is an invalid form and never reaches
    // here. A has fiyatı is the exception on purpose — null is what it means.
    const scrapRates = sheet.scrapRates.map((draft) => ({
      purity: draft.purity,
      buyFineness: draft.buyFineness ?? 0,
      sellFineness: draft.sellFineness ?? 0,
      pureFineness: draft.pureFineness ?? 0,
    }));

    const coinRates = sheet.coinRates.map((draft) => ({
      goldCoinId: draft.goldCoinId,
      code: draft.code,
      buyPureGoldGrams: draft.buyPureGoldGrams ?? 0,
      sellPureGoldGrams: draft.sellPureGoldGrams ?? 0,
      pureGoldGrams: draft.pureGoldGrams ?? 0,
    }));

    const barRates = sheet.barRates.map((draft) => ({
      purity: draft.purity,
      pureFineness: draft.pureFineness ?? 0,
    }));

    const fineRates = sheet.fineRates.map((draft) => ({
      metal: draft.metal,
      currency: draft.currency,
      gramPrice: draft.gramPrice,
    }));

    const failure = await submitToApi(field, (options) =>
      this.api.saveValuationSettings({ scrapRates, coinRates, barRates, fineRates }, options),
    );
    if (failure) return failure;

    this.toast.success(this.t('valuationSettings.saved'));
    this.reload();
    return undefined;
  }

  /**
   * Throws the edits away and asks the server again.
   *
   * <p>One method for "vazgeç" and for the load error's retry: the buffer is a `linkedSignal` off the
   * resource, so re-fetching is what restores it.</p>
   */
  protected reload(): void {
    this.resource.reload();
  }
}
