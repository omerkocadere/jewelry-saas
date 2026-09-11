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
import { outputFromObservable, rxResource, toObservable } from '@angular/core/rxjs-interop';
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
 * The refusals a fresh look at this feed can lift.
 *
 * <p>All of them mean the same thing to a screen: the write reached the point where it had to say
 * what one has gram costs, and nothing could. Two are the drawer's own gates — it will not take a
 * valuable in without a cost, and will not let one out without recording what the movement fetched —
 * and the third is the residual conversion's. Asking again turns the quiet read-out into the input
 * the counter types in, with the last-known figure and its age beside it, and the same tap goes
 * through. See {@link PureGoldRate.refresh}.</p>
 *
 * <p><b>`SilverRateUnavailable` is deliberately not here.</b> This control quotes has and only has,
 * so a gold-rate field against a silver residual would be a box that cannot lift the refusal — a
 * screen that looks broken rather than a shop with no silver rate.</p>
 *
 * <p><b>A predicate now, where two bare constants used to be enough.</b> The reasoning was that one
 * more `===` costs a screen less than a second way of asking — true at two, and it stopped being
 * true the moment `Vault.DepartureNotPriced` arrived: a drawer sale during an outage refuses with
 * the one code the POS did not name, and the seller was left on a screen with no rate field and no
 * retry that could ever succeed. The set is what a fourth refusal joins without anybody having to
 * remember the screens that read it.</p>
 */
export const RATE_REFUSALS: ReadonlySet<string> = new Set([
  'Vault.ArrivalNotCosted',
  'Vault.DepartureNotPriced',
  'ExchangeRate.Query.GoldRateUnavailable',
]);

/** Whether this failure is one a fresh rate could get past. */
export function isRateRefusal(code: string | undefined): boolean {
  return code !== undefined && RATE_REFUSALS.has(code);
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
 * <p><b>The feed's own figure never leaves this component.</b> `enteredRate` carries what a person
 * typed and nothing else; the read-out draws `feedRate()` internally. The two used to be one model,
 * and that conflation is what let a healthy screen post the feed's own number back as a
 * <i>declaration</i>: with the server's freshness window lapsed but the client still holding what it
 * fetched on mount, the handler found no feed rate, fell back to the client's figure and stamped it
 * `Entered` — on a number nobody typed, with no input ever shown. The design refused exactly that
 * ("o zaman kimsenin yazmadığı bir rakam Entered diye kaydedilirdi"). Gating the send on the input
 * being visible would only have <i>checked</i> that bug; a model that cannot hold the feed's figure
 * makes it unrepresentable.</p>
 *
 * <p><b>Two channels, two directions, on purpose.</b> `enteredRate` is a `model` because the parent
 * genuinely writes it — both dialogs clear it on every open. `satisfiedChange` is an output because
 * the parent must never write it: whether this control has what a write needs is derived from state
 * only this component can see, and three parents re-deriving it is three chances to get it
 * wrong.</p>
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
   * The figure a person typed at this counter, and nothing else. `null` whenever nobody has —
   * including every moment the feed is answering, which is most of them.
   *
   * <p>This is what a consumer puts on the wire, as the command's own `enteredPureGoldRate`. It is
   * never seeded from the feed and never seeded from history: the last-known figure and its age are
   * drawn as a muted caption under the input, worded as history ("Son bilinen: …"), so that
   * confirming a stale number stays a deliberate act rather than a field the counter tabs past. See
   * the class docblock for what the old two-meaning model cost.</p>
   */
  readonly enteredRate = model<number | null>(null);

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
   * read; see `valueOr`. A refresh keeps the previous answer (`reload()` leaves the value in place),
   * so this does not blink to `null` once a minute.
   */
  private readonly quoted = valueOr(this.quote, null);

  /**
   * Whether the <b>first</b> answer for this currency is still in flight. Angular draws that line
   * itself: `status()` is `'loading'` only while `extRequest.reload === 0`, which is a fresh request
   * — a first mount or a currency switch — and `'reloading'` for every `reload()` after it.
   *
   * <p><b>Not `isLoading() && !hasValue()`.</b> That reads correctly for a refresh over a resolved
   * answer and wrongly for a refresh over a <i>failed</i> one: reloading from `'error'` is allowed,
   * `isLoading()` covers `'reloading'`, and `hasValue()` stays false while the error stands — so both
   * terms were true and the template flipped out of `needsInput` into "Kur alınıyor…" for the length
   * of every failed request. That tears the `<p-inputnumber>` out of the DOM once a minute, taking
   * focus and the phone's keyboard with it, mid-sale, on the one screen this exists for. The typed
   * figure survived in the model; the interruption is the defect.</p>
   */
  protected readonly isLoading = computed(() => this.quote.status() === 'loading');

  /**
   * The feed's own figure once it has genuinely answered — `null` otherwise. The read-out renders
   * this and it never leaves the component; see the class docblock.
   */
  protected readonly feedRate = computed(() => this.quoted()?.gramRate ?? null);

  /**
   * Whether the screen must show the required-input state right now.
   *
   * <p>`needsEntry` alone is true for the entire first fetch too, since `quoted()` reads `null`
   * until the first response lands — see `valueOr`. Gated here on `isLoading()` so that window
   * renders as quiet rather than as the outage banner: mounting on a slow connection, or switching
   * currency while the new rate is in flight, would otherwise flash the warning and a required field
   * on every open. That is how a counter learns to ignore the one banner that matters.</p>
   */
  protected readonly needsInput = computed(() => !this.isLoading() && needsEntry(this.quoted()));

  /**
   * Whether this control holds the figure a write needs: the feed answered, or somebody typed one.
   *
   * <p>The only question the three parents ask, and the one they cannot answer for themselves — the
   * feed's figure is deliberately invisible to them. Read as "no" through the first fetch, which is
   * what keeps a submit button disabled until this screen knows what it will seal at rather than
   * letting the tap discover it.</p>
   */
  private readonly satisfied = computed(
    () => this.feedRate() !== null || this.enteredRate() !== null,
  );

  /** {@link satisfied}, for the parent's submit gate. See the class docblock for why it is an output. */
  readonly satisfiedChange = outputFromObservable(toObservable(this.satisfied));

  /**
   * Asks the feed again, for a parent whose write was just refused because nothing could price it.
   *
   * <p>The quote is fetched when {@link currency} changes and at no other time, so a screen drawn
   * while the feed was healthy keeps its read-out through an outage that begins afterwards: the
   * counter taps, the server refuses, and the retry meets the identical screen with no field on it.
   * A counter that cannot get past its own screen is the one thing this control exists to
   * prevent.</p>
   *
   * <p><b>Driven by the refusal, not by a clock.</b> An interval pays on every open tab all day to
   * notice something the tap notices for nothing — and the tap is the only moment the answer changes
   * anything, since a refused write leaves the basket exactly as it was. {@link isRateRefusal} is
   * what a screen asks of the failure it caught.</p>
   *
   * <p>`reload()` rather than a fresh request: it keeps the previous answer on screen while the new
   * one is in flight, and is a documented no-op while the first load is still running.</p>
   */
  refresh(): void {
    this.quote.reload();
  }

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
    const entered = this.enteredRate();
    if (entered === null) return null;

    const percent = deviationPercent(this.quoted()?.lastKnown ?? null, entered);
    return percent !== null && percent >= DEVIATION_WARNING_PERCENT ? percent : null;
  });

  constructor() {
    // A typed figure belongs to one currency and to one silence, and this is the whole of what
    // clears it.
    //
    // `currency` tracked: a rate typed for lira is not the dollar's, and the field would otherwise
    // carry it across the switch on a control that no longer says which currency it means.
    //
    // `feedRate` tracked, and non-null is what matters: the moment the feed can speak it is the only
    // authority — the server ignores a declared figure outright — so a number typed during the
    // outage is history, not this write's rate. Leaving it would also let a feed that goes quiet
    // again a minute later re-arm the submit button on a figure nobody has looked at since.
    //
    // Everything after is `untracked`, so writing the model here never re-triggers this.
    effect(() => {
      this.currency();
      this.feedRate();

      untracked(() => {
        if (this.enteredRate() !== null) this.enteredRate.set(null);
      });
    });
  }
}
