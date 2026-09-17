import { Component, computed, inject, linkedSignal, LOCALE_ID } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { applyEach, form, max, min, type FieldTree, type SchemaPath } from '@angular/forms/signals';
import type { Karat, ValuationSettingsDto } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { getKaratFinenessMark, getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

/**
 * The smallest and largest milyem a box can hold, mirroring `SaveValuationSettingsCommandValidator`.
 *
 * <p>The server refuses `<= 0` and `> 1` and keeps four decimals. The floor is one ten-thousandth
 * rather than a bare "above zero" because that is the smallest positive figure a four-decimal box
 * can produce; a fineness of nothing would pay a customer nothing for their gold.</p>
 */
const MIN_FINENESS = 0.0001;
const MAX_FINENESS = 1;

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

/**
 * The form model. An object around the array rather than the array itself, because the server keys
 * its field errors `scrapRates[0].buyFineness` and {@link submitToApi} walks that path from the root.
 */
interface ScrapRateSheet {
  scrapRates: ScrapRateDraft[];
}

/** What a hallmark's row shows beside its boxes. */
interface ScrapRateRow {
  /** The karat, so the three `<label for>` pairs stay unique on a sheet of seven rows. */
  readonly purity: Karat;
  /** "22K (916)" — the hallmark in the name, so the gap a buying milyem takes reads at a glance. */
  readonly name: string;
}

/** The bounds a single milyem carries. One function for the three, because they are one rule. */
function finenessRules(path: SchemaPath<number | null>): void {
  requiredWhenTouched(path);
  min(path, MIN_FINENESS);
  max(path, MAX_FINENESS);
}

/**
 * The shop's milyem on scrap: what it pays on, what it charges on, and what it counts a gram as.
 *
 * <p><b>Why this screen exists at all.</b> A jeweler takes 22K scrap in at around 890‰, not its 916‰
 * hallmark, and sells it on above what it paid. Until these are set every figure falls back to the
 * hallmark, which is a shop buying and selling metal at exactly what it is worth — correct
 * arithmetic, and no margin.</p>
 *
 * <p><b>Three figures per hallmark, and they answer different questions.</b> Alış and satış are
 * prices — multiplied by the day's has altın gram rate they are the lira the counter quotes. The has
 * milyemi is what the metal <i>is</i>: it decides the drawer's has total and a fiş's profit, and
 * nothing else. A shop buying 22K at 0,890 and counting it at 0,916 has written 26 milyem of profit
 * the moment the metal crossed the counter — which is the sentence printed over the sheet.</p>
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
    GuideDrawer,
    InputNumber,
    LoadError,
    Message,
    PageHeader,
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
  private readonly sheet = linkedSignal<ScrapRateSheet>(() => ({
    scrapRates: (this.saved()?.scrapRates ?? []).map((rate) => ({ ...rate })),
  }));

  protected readonly sheetForm = form(
    this.sheet,
    (path) => {
      // No ordering rule between the three, deliberately — the server has none either. Buying above
      // the hallmark to win a customer, or selling below it to clear stock, is a commercial decision
      // the software has no business refusing; `countsOverHallmark` says so out loud instead.
      applyEach(path.scrapRates, (rate) => {
        finenessRules(rate.buyFineness);
        finenessRules(rate.sellFineness);
        finenessRules(rate.pureFineness);
      });
    },
    { submission: { action: (field) => this.send(field) } },
  );

  /** One row per hallmark, index-aligned with `sheetForm.scrapRates`. */
  protected readonly rows = computed<ScrapRateRow[]>(() =>
    this.sheet().scrapRates.map((draft) => ({
      purity: draft.purity,
      name: getKaratLabel(draft.purity),
    })),
  );

  /**
   * Hallmarks whose has milyemi counts more gold than the mark contains.
   *
   * <p><b>A warning, never a block.</b> An assay can genuinely read a point over the mark, and the
   * server refuses nothing but a fineness outside 0–1. What the shop must not be is silent about it:
   * the has milyemi is what a fiş's profit and the drawer's has total are made of, so counting 22K at
   * 0,930 writes 14 milyem of profit on every gram bought and puts gold in the drawer total that no
   * refinery will ever pay for.</p>
   *
   * <p>Buying or selling over the mark needs no warning: those are prices, and the fiş already shows
   * what they cost against the has milyemi.</p>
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

  /**
   * Sends the sheet as it stands.
   *
   * <p>`submitToApi` rather than a bare call: the server names the row and the field it refused
   * (`scrapRates[3].pureFineness`), and this is what puts that message under the box that has to
   * change instead of flattening seven rows into one toast.</p>
   */
  private async send(field: FieldTree<ScrapRateSheet>) {
    const scrapRates = this.sheet().scrapRates.map((draft) => ({
      purity: draft.purity,
      // Non-null by the time the action runs: `submit()` marks the tree touched before reading
      // validity, so a cleared box is an invalid form and never reaches here.
      buyFineness: draft.buyFineness ?? 0,
      sellFineness: draft.sellFineness ?? 0,
      pureFineness: draft.pureFineness ?? 0,
    }));

    const failure = await submitToApi(field, (options) =>
      this.api.saveValuationSettings({ scrapRates }, options),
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
