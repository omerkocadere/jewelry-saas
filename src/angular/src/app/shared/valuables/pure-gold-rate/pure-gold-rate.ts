import {
  Component,
  computed,
  DOCUMENT,
  effect,
  inject,
  input,
  LOCALE_ID,
  model,
  untracked,
} from '@angular/core';
import { outputFromObservable, rxResource, toObservable, toSignal } from '@angular/core/rxjs-interop';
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
import { EMPTY, fromEvent, interval } from 'rxjs';
import { map, scan, startWith, switchMap } from 'rxjs/operators';

/** How far a typed rate may drift from the last known one before the counter is asked to confirm it. */
export const DEVIATION_WARNING_PERCENT = 10;

/**
 * How often the feed is re-asked while this is on screen and the tab is in front.
 *
 * <p><b>Why it refreshes at all.</b> The request fires when `currency` changes and never again, so a
 * POS tab drawn while the feed was healthy keeps showing the read-out through an outage that starts
 * afterwards — and the design's stated recovery ("reddedilir, ekran uyarır, tek tekrar") does not
 * exist, because the retry meets the identical screen with no field on it.</p>
 *
 * <p><b>A minute, read against a fifteen-minute window.</b> Production seals at
 * `ExchangeRateOptions.MaxRateAgeMinutes` = 15, so the screen is at worst a minute behind the
 * server's own verdict — the counter learns the feed has gone quiet while the customer is still
 * being served, rather than on the tap. Anything much slower and a whole conversation happens
 * against a read-out that is already wrong; anything much faster buys nothing, since the server's
 * answer only changes on the quarter-hour boundary the window draws. The backend caches its snapshot
 * for five seconds, so the cost is one cheap request a minute per open tab, and none behind a hidden
 * one.</p>
 */
const RATE_REFRESH_MS = 60_000;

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
  // The token rather than the global, to stay SSR-safe like every other document reader here.
  private readonly document = inject(DOCUMENT);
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

  /**
   * Ticks while the tab is in front, and stops entirely while it is behind.
   *
   * <p>The shape `valuable-quote` already uses for a dialog that is not on screen: a `switchMap`ped
   * interval that is torn down rather than left running for the lifetime of a POS tab somebody left
   * open overnight. See {@link RATE_REFRESH_MS} for the cadence and why.</p>
   */
  private readonly refreshTick = toSignal(
    fromEvent(this.document, 'visibilitychange').pipe(
      startWith(null),
      map(() => this.document.visibilityState === 'visible'),
      // `startWith(0)` inside the switchMap: coming back to a tab that sat hidden asks again at
      // once, which is precisely when the answer is most likely to have changed.
      switchMap((visible) => (visible ? interval(RATE_REFRESH_MS).pipe(startWith(0)) : EMPTY)),
      // Outside it, so a restart continues the count rather than emitting 0 again — signals compare
      // with `Object.is`, and a repeated 0 is not a change, so that refresh would be dropped.
      scan((n) => n + 1, 0),
    ),
    { initialValue: 0 },
  );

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
   * Whether the <b>first</b> answer is still in flight. A background refresh is not loading: the
   * screen already has an answer to show, and letting `reload()` count here would flash
   * "Kur alınıyor…" over the read-out once a minute for as long as a fiş is open.
   */
  protected readonly isLoading = computed(() => this.quote.isLoading() && !this.quote.hasValue());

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
    // Re-asks the feed on the cadence above. `reload()` rather than a new `params` object: a changed
    // request drops the resolved stream, so `value()` goes undefined and the read-out would blank to
    // "Kur alınıyor…" every minute. A reload keeps the same request, so the previous answer stands
    // until the new one lands. Reloading while the *first* load is still in flight is a documented
    // no-op, which is what the tick fired at construction does.
    effect(() => {
      this.refreshTick();
      untracked(() => this.quote.reload());
    });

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
