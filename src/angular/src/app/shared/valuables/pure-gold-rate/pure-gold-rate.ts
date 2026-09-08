import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  model,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type { DisplayCurrency, GetMetalGramRateParams, MetalGramRateDto } from '@core/api/models';
import { SettlementUnit } from '@core/api/models';
import { injectT, LanguageManager } from '@core/i18n';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { valueOr } from '@core/utils/resource-value';
import { formatMoney, SettlementPipe } from '@shared/money';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';

/** How far a typed rate may drift from the last known one before the counter is asked to confirm it. */
export const DEVIATION_WARNING_PERCENT = 10;

/**
 * Whether the transaction rate has to come from the counter's own hand rather than the feed.
 *
 * <p>Every hall the feed cannot answer collapses to the same true/false. `dto === null` covers the
 * request itself having no answer yet — loading, or failed outright; see `valueOr`, which reduces
 * both of those to `null` because `resource.value()` throws while errored. `dto.gramRate === null`
 * covers the feed responding but having nothing usable — silent for this currency, or one it has
 * never quoted at all. Only a non-null `gramRate` is the feed genuinely answering; every other case
 * is the human's turn to type it.</p>
 */
export function needsEntry(dto: MetalGramRateDto | null): boolean {
  return dto === null || dto.gramRate === null;
}

/**
 * How far a typed figure sits from the last known rate, as a rounded percentage — `null` when there
 * is nothing to measure against.
 *
 * <p>`lastKnown` is guarded against `null` *and* against `<= 0`: a rate is never zero or negative, so
 * a non-positive "last known" is not a rate to compare against, it is the absence of one. Comparing
 * against it would divide by zero or a negative and hand the template a `NaN`/negative-percent
 * warning to print instead of the quiet "nothing to compare against" this returns.</p>
 */
export function deviationPercent(lastKnown: number | null, entered: number): number | null {
  if (lastKnown === null || lastKnown <= 0) return null;
  return Math.round((Math.abs(entered - lastKnown) / lastKnown) * 100);
}

/**
 * The transaction rate for a has-gram line: a quiet read-out while the gram-rate feed can answer, a
 * required input the instant it goes silent — and quiet again, never the alarm, for the moment in
 * between where the feed simply has not answered yet (first mount, or a currency switch still in
 * flight). See `needsInput`.
 *
 * <p>Three screens price a has-gram line off the same feed — POS sell, POS buy, and the vault
 * count-adjustment dialog that seals a residual — and all three hit the same wall: the backend
 * refuses to seal at a stale rate, so whichever of them happens to be open when the feed goes down
 * needs the counter to type the number by hand rather than stall the sale with a customer waiting.
 * One component rather than three copies, hence `shared/valuables` — the folder is earned by exactly
 * these three consumers.</p>
 *
 * <p><b>`rate` is the only figure the write path ever sees, and it is never pre-filled from
 * history.</b> While the feed answers, `rate` mirrors `gramRate` exactly — there is no field to edit,
 * so what is on screen is what gets written. The moment the feed goes silent, `rate` is reset to
 * `null` rather than seeded with `lastKnown`: the last-known figure and when it was seen are drawn
 * only as a muted caption under the input, worded as history ("Son bilinen: …"), never bound to the
 * field and never formatted as a price. Seeding the field would make a number nobody actually chose
 * look like one the counter typed — exactly the stale rate the backend already refuses to seal at,
 * now dressed up as a fresh entry. `null` is what keeps "you must enter it" true rather than a
 * suggestion the counter can leave untouched.</p>
 */
@Component({
  selector: 'app-pure-gold-rate',
  imports: [FormsModule, FloatLabel, InputNumber, Message, SettlementPipe],
  templateUrl: './pure-gold-rate.html',
  // `flex flex-col gap-1`, not `contents`: unlike VaultContents this component draws its own rows —
  // the warning banner, the input, the caption — and owns the vertical rhythm between them.
  host: { class: 'flex flex-col gap-1' },
})
export class PureGoldRate {
  private readonly exchangeRates = inject(ExchangeRatesService);
  private readonly language = inject(LanguageManager);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** The document's currency — TRY, USD or EUR. What the rate itself is denominated in. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * Prefix for this instance's DOM ids. `pos-screen` can mount this three times at once (sell,
   * buy, and the vault count-adjustment dialog) — a bare `pureGoldRate` id would make every
   * `<label for>` after the first one focus somebody else's field, and on a phone that label *is*
   * the float-label's tap target.
   */
  readonly idPrefix = input('pureGoldRate');

  /**
   * The rate to seal the line at: the feed's own figure while it answers, the counter's own typed
   * number the moment it does not. `null` while nothing usable exists yet — a caller must not let a
   * `null` reach the write path.
   */
  readonly rate = model<number | null>(null);

  /** Keeps "Son bilinen: … dakika önce" counting forward while this sits open through a sale. */
  private readonly tick = injectMinuteTick();

  private readonly quote = rxResource({
    params: (): GetMetalGramRateParams => ({
      Unit: SettlementUnit.PureGoldGram,
      Currency: this.currency(),
    }),
    stream: ({ params }) => this.exchangeRates.getMetalGramRate(params),
  });

  /**
   * The feed's answer, or `null` while it is loading, has failed, or has nothing for this currency.
   * `resource.value()` throws in the error state, so this — not `quote.value()` — is the only safe
   * read; see `valueOr`.
   */
  private readonly quoted = valueOr(this.quote, null);

  /** Whether the fetch (first load, or a reload after `currency` changed) is still in flight. */
  protected readonly isLoading = computed(() => this.quote.isLoading());

  /**
   * The feed's own figure once it has genuinely answered — `null` otherwise. The display state
   * renders this, never the two-way `rate` model: a caller may already be writing a restored draft
   * into `rate` (this mounts three times, each with its own caller-owned value), and that draft
   * must never appear under "İşlem kuru" dressed up as the feed's own answer.
   */
  protected readonly feedRate = computed(() => this.quoted()?.gramRate ?? null);

  /**
   * Whether the screen must show the required-input state right now.
   *
   * <p>`needsEntry` alone is true for the entire first fetch too, since `quoted()` reads `null`
   * until the first response lands — see `valueOr`. Gated here on `!quote.isLoading()` so that
   * window renders as quiet rather than as the outage banner: mounting on a slow connection, or
   * switching currency while the new rate is in flight, would otherwise flash the warning and a
   * required field on every open. That is how a counter learns to ignore the one banner that
   * matters.</p>
   */
  protected readonly needsInput = computed(() => !this.isLoading() && needsEntry(this.quoted()));

  /**
   * The last-known figure and when it was seen, formatted for the caption. `null` when the feed has
   * never quoted this currency at all, which is `rate.noneAtAll`'s cue instead.
   */
  protected readonly lastKnown = computed<{ rate: string; at: string } | null>(() => {
    const dto = this.quoted();
    if (dto?.lastKnown == null) return null;

    this.tick();
    return {
      rate: formatMoney(dto.lastKnown, this.locale, this.currency()),
      at: formatRelativeTime(dto.lastKnownAsOf, this.language.currentDateFnsLocale()),
    };
  });

  /**
   * How far the counter's typed figure sits from the last known one — `null` below the warning
   * threshold, so the template's `@if` doubles as the guard against ever showing a 0% "sapıyor".
   */
  protected readonly deviation = computed(() => {
    const entered = this.rate();
    if (entered === null) return null;

    const percent = deviationPercent(this.quoted()?.lastKnown ?? null, entered);
    return percent !== null && percent >= DEVIATION_WARNING_PERCENT ? percent : null;
  });

  constructor() {
    // The one place `rate` is written from the feed side. `dto` is read outside `untracked`, so this
    // re-fires on every resolution — the currency switched, the feed came back, it went silent — and
    // everything that follows is `untracked` so writing `rate` here never re-triggers itself.
    effect(() => {
      const dto = this.quoted();

      untracked(() => {
        if (dto?.gramRate != null) {
          if (this.rate() !== dto.gramRate) this.rate.set(dto.gramRate);
          return;
        }

        // The feed cannot answer for this currency right now. Whatever was on screen a moment ago —
        // the feed's own figure from before it went quiet, or a number typed for a currency the
        // counter has since switched away from — is not this currency's rate any more. Clearing it
        // is what keeps the required field genuinely empty rather than quietly carrying a stale
        // number forward as if it were still live.
        if (this.rate() !== null) this.rate.set(null);
      });
    });
  }
}
