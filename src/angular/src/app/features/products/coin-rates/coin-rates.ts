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
import type { CoinRateDto, GetMetalGramRateParams } from '@core/api/models';
import { SettlementUnit } from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { formatMoney } from '@shared/money';
import { GuideDrawer, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

/**
 * The smallest and largest multiplier the sheet can hold, mirroring `SaveCoinRatesCommandValidator`.
 *
 * <p>The server refuses `<= 0` and `>= 1000`. The floor is one thousandth rather than a bare "above
 * zero" because the box carries three decimals, so that is the smallest positive figure it can
 * produce; the ceiling is the largest for the same reason. The market's heaviest piece — a
 * beşibirlik — is 33 has grams, so three figures is already a slipped decimal point.</p>
 */
const MIN_MULTIPLIER = 0.001;
const MAX_MULTIPLIER = 999.999;

/**
 * One coin's three multipliers while the sheet is being edited.
 *
 * <p>Nullable where `CoinRateDto` is not: `p-inputnumber` reports a cleared box as `null`, and a
 * model that could not hold one would take an empty field as a zero and send it. Null is what
 * `requiredWhenTouched` refuses, which is the honest place for "a multiplier of nothing" to stop.</p>
 */
interface CoinRateDraft {
  readonly goldCoinId: number;
  readonly code: string;
  pureGoldGrams: number | null;
  buyPureGoldGrams: number | null;
  sellPureGoldGrams: number | null;
}

/**
 * The form model. An object around the array rather than the array itself, because the server keys
 * its field errors `rates[0].buyPureGoldGrams` and {@link submitToApi} walks that path from the root.
 */
interface CoinRateSheet {
  rates: CoinRateDraft[];
}

/** What a coin's row shows beside its boxes — its name, and what today's rate makes of it. */
interface CoinRateRow {
  /** The coin's own id, so the three `<label for>` pairs survive a sheet that gains a coin. */
  readonly id: number;
  readonly name: string;
  readonly buyPrice: string | null;
  readonly sellPrice: string | null;
}

/**
 * The bounds a single multiplier carries. One function for the three, because they are one rule —
 * see {@link MIN_MULTIPLIER}.
 *
 * <p>Typed at the root path kind, which is what a child and an array item are both assignable to
 * (`PathKind.Root[ɵɵTYPE]` lists all three), so the same rules apply inside `applyEach`.</p>
 */
function multiplierRules(path: SchemaPath<number | null>): void {
  requiredWhenTouched(path);
  min(path, MIN_MULTIPLIER);
  max(path, MAX_MULTIPLIER);
}

/**
 * Sarrafiye — what the shop counts a minted coin as, and what it pays and charges for one.
 *
 * <p><b>Three has figures per piece, and they answer different questions.</b> The has çarpanı is what
 * the coin <i>is</i>: it decides the drawer's has total and a fiş's profit, and nothing else. The alış
 * and satış çarpanı are prices — multiplied by the day's has altın gram rate they are the lira the
 * counter quotes. A shop that buys a çeyrek at 1,585 and books it at 1,605 has written 0,020 has of
 * profit the moment the piece came over the counter, which is the sentence at the top of the
 * screen.</p>
 *
 * <p><b>Nothing here is optional and nothing here is blank.</b> The server answers with every coin it
 * trades, filled in from the tenant's own row or from the catalog convention, so the screen never has
 * to show "not configured" and the jeweler never discovers a missing row by meeting a price they did
 * not expect.</p>
 *
 * <p>The whole sheet saves at once, on `ValuationSettings`' reasoning: these figures are a spread, and
 * landing half an edit leaves the counter quoting a pair nobody chose.</p>
 */
@Component({
  selector: 'app-coin-rates',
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
  templateUrl: './coin-rates.html',
})
export class CoinRates {
  private readonly api = inject(ValuationSettingsService);
  private readonly exchangeRates = inject(ExchangeRatesService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  // The spinners answer to the same bounds the schema validates against, so the box cannot reach a
  // value the sheet would then refuse to save.
  protected readonly minMultiplier = MIN_MULTIPLIER;
  protected readonly maxMultiplier = MAX_MULTIPLIER;

  // Toast suppressed: the template draws this failure inline with its own retry, and without it the
  // same failure would reach the jeweler twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getCoinRates(suppressErrors()),
  });

  private readonly saved = valueOr<CoinRateDto[], CoinRateDto[]>(this.resource, []);

  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /**
   * The edit buffer, re-seeded whenever the server answer changes — which is what makes "vazgeç" a
   * plain `reload()`. Rows are copied rather than shared, so the sheet the reload restores from is
   * never the one being typed into.
   */
  private readonly sheet = linkedSignal<CoinRateSheet>(() => ({
    rates: this.saved().map((rate) => ({ ...rate })),
  }));

  protected readonly sheetForm = form(
    this.sheet,
    (path) => {
      applyEach(path.rates, (rate) => {
        multiplierRules(rate.pureGoldGrams);
        multiplierRules(rate.buyPureGoldGrams);
        multiplierRules(rate.sellPureGoldGrams);

        // Mirrors the server's one ordering rule. Buying a piece for more has than it is sold for
        // loses metal on every round trip of the same coin, with nothing on screen saying why the
        // drawer keeps shrinking. The has çarpanı is deliberately unbounded against the other two:
        // sitting above the alış çarpanı is the ordinary case, and that gap is the profit.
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
    },
    { submission: { action: (field) => this.send(field) } },
  );

  /**
   * Today's has altın gram rate, for the price preview under each coin.
   *
   * <p>Its own read rather than a shared one: `LookupData` owns what a session loads once, and a rate
   * is the opposite of that. The screen quotes in the tenant's own currency, so a shop keeping its
   * books in euro reads euro prices rather than a lira figure it would have to convert in its
   * head.</p>
   *
   * <p>Errors are left to the interceptor, and the preview simply goes quiet: a shop can set its
   * multipliers perfectly well with the feed down, and a second error panel on this screen would say
   * the sheet failed to load when it did not.</p>
   */
  private readonly quote = rxResource({
    params: (): GetMetalGramRateParams => ({
      Unit: SettlementUnit.PureGoldGram,
      Currency: this.lookup.preferredCurrency(),
    }),
    stream: ({ params }) => this.exchangeRates.getMetalGramRate(params),
  });

  private readonly quoted = valueOr(this.quote, null);

  /** The feed's figure, or null while it is loading, has failed, or has nothing for this currency. */
  private readonly gramRate = computed(() => this.quoted()?.gramRate ?? null);

  /**
   * One row per coin, index-aligned with `sheetForm.rates`.
   *
   * <p>Derived from the model rather than from the server's answer, so the preview follows the figure
   * being typed instead of the one last saved — which is the whole point of showing it: the jeweler
   * sees the lira the counter will quote before pressing Kaydet.</p>
   */
  protected readonly rows = computed<CoinRateRow[]>(() => {
    const rate = this.gramRate();
    const currency = this.lookup.preferredCurrency();

    const price = (multiplier: number | null): string | null =>
      rate !== null && multiplier !== null
        ? formatMoney(multiplier * rate, this.locale, currency)
        : null;

    return this.sheet().rates.map((draft) => ({
      id: draft.goldCoinId,
      name: this.t(`goldCoin.${draft.code}`),
      buyPrice: price(draft.buyPureGoldGrams),
      sellPrice: price(draft.sellPureGoldGrams),
    }));
  });

  /**
   * Sends the sheet as it stands.
   *
   * <p>`submitToApi` rather than a bare call: the server names the row and the field it refused
   * (`rates[3].buyPureGoldGrams`), and this is what puts that message under the box that has to
   * change instead of flattening fourteen rows into one toast.</p>
   */
  private async send(field: FieldTree<CoinRateSheet>) {
    const rates = this.sheet().rates.map((draft) => ({
      goldCoinId: draft.goldCoinId,
      code: draft.code,
      // Non-null by the time the action runs: `submit()` marks the tree touched before reading
      // validity, so a cleared box is an invalid form and never reaches here.
      pureGoldGrams: draft.pureGoldGrams ?? 0,
      buyPureGoldGrams: draft.buyPureGoldGrams ?? 0,
      sellPureGoldGrams: draft.sellPureGoldGrams ?? 0,
    }));

    const failure = await submitToApi(field, (options) =>
      this.api.saveCoinRates({ rates }, options),
    );
    if (failure) return failure;

    this.toast.success(this.t('coinRates.saved'));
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
