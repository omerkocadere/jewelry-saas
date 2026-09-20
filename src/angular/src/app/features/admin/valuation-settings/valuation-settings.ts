import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { applyEach, form, max, min, type FieldTree, type SchemaPath } from '@angular/forms/signals';
import type { DisplayCurrency, FineMetal, Karat, ValuationSettingsDto } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { MAX_MONEY_AMOUNT } from '@core/constants/money.constants';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { DEVIATION_WARNING_PERCENT, deviationPercent, SettlementPipe } from '@shared/money';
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

/** The bounds a single scrap milyem carries. One function for the three, because they are one rule. */
function finenessRules(path: SchemaPath<number | null>): void {
  requiredWhenTouched(path);
  min(path, MIN_FINENESS);
  max(path, MAX_FINENESS);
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
 * <p><b>Three sections, and they answer different questions.</b></p>
 * <ul>
 *   <li><b>Hurda.</b> Alış and satış are prices — multiplied by the day's has altın gram rate they are
 *   the lira the counter quotes. The hasa dönüşüm çarpanı is what the metal <i>is</i>: it decides the
 *   drawer's has total and a fiş's profit, and nothing else. A shop buying 22K at 0,890 and counting it
 *   at 0,916 has written 26 milyem of profit the moment the metal crossed the counter.</li>
 *   <li><b>Külçe.</b> One figure, because a bar's two prices are published — the market quotes one at
 *   each hallmark it trades. What is left to decide is what the shop counts it as, and a stamped bar
 *   is worth more than its metal, which is why this is the only box allowed past 1.</li>
 *   <li><b>Has fiyatı.</b> Not a çarpan at all but a price, and the one figure here that outranks the
 *   market. Set it and the shop trades off its own board; leave it empty and the feed answers.</li>
 * </ul>
 *
 * <p>Sarrafiye has its own screen: a coin is priced from the shop's has multipliers rather than from a
 * milyem on a weight, so the two sheets have nothing in common but the has rate they multiply. The
 * two are built the same way on purpose — see `CoinRates`.</p>
 *
 * <p>The whole sheet saves at once. These numbers are a spread, and landing half an edit leaves the
 * shop trading on a pair nobody chose.</p>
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
  private readonly toast = inject(ToastHelper);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // The spinners answer to the same bounds the schema validates against, so a box cannot reach a
  // value the sheet would then refuse to save.
  protected readonly minFineness = MIN_FINENESS;
  protected readonly maxFineness = MAX_FINENESS;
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
      this.api.saveValuationSettings({ scrapRates, barRates, fineRates }, options),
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
