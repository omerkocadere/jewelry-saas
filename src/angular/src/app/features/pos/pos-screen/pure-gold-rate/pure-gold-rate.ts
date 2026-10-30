import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, LOCALE_ID, output } from '@angular/core';
import { outputFromObservable, rxResource, toObservable } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { CounterRateDto, DisplayCurrency, GetCounterRateParams } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { injectT, LanguageManager } from '@core/i18n';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { tickWhile } from '@core/utils/reload-while';
import { heldValue } from '@core/utils/resource-value';
import {
  DEVIATION_WARNING_PERCENT,
  deviationPercent,
  formatMoney,
  SettlementPipe,
} from '@shared/money';
import { reportingRefusal, type RateLockHolder } from '@shared/pricing/rate-lock';
import { ButtonDirective } from 'primeng/button';
import { FloatLabel } from 'primeng/floatlabel';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { map } from 'rxjs/operators';

/**
 * The basket's rate lock as the rate read-out is shown it — as much of `RateLockHolder` as the row
 * uses. See `PureGoldRate.lock`.
 */
export type ReadOutLock = Pick<RateLockHolder, 'id' | 'deadline' | 'expired' | 'refuse'>;

/** One answer, with the money it was asked in and the lock it was asked on — see `PureGoldRate.quoted`. */
interface CounterRateAnswer {
  readonly dto: CounterRateDto;
  readonly currency: DisplayCurrency;
  /** The rate lock the answer was read on, or null for one read on none — the rate of the moment. */
  readonly rateLockId: string | null;
}

/**
 * Whether the transaction rate has to come from the counter's own hand.
 *
 * <p>Every case nothing can answer collapses to the same true/false. `dto === null` covers the
 * request itself having no answer yet — loading, or failed outright; see `PureGoldRate.quoted`,
 * which reads both of those as `null`. `dto.gramRate === null` covers the server answering with
 * nothing in force — the feed silent for this currency. Only a non-null `gramRate` is a rate the
 * fiş would be sealed at; every other case is the human's turn to type it.</p>
 */
export function needsEntry(dto: CounterRateDto | null): boolean {
  return dto === null || dto.gramRate === null;
}

/**
 * The refusals a fresh look at this feed can lift.
 *
 * <p>Each means the same thing to the counter: completing the fiş reached the point where it had to
 * say what one has gram costs — to value a money line in has, or to carry a residual in gold — and
 * nothing could. Asking again turns the quiet read-out into the input the counter types in, with the
 * last-known figure and its age beside it, and the same tap goes through. See
 * {@link PureGoldRate.refresh}.</p>
 *
 * <p><b>`SilverRateUnavailable` is deliberately not here.</b> This control quotes has and only has,
 * so a gold-rate field against a silver residual would be a box that cannot lift the refusal — a
 * screen that looks broken rather than a tenant with no silver rate.</p>
 *
 * <p><b>A set behind a predicate, even with one member.</b> Every screen that lifts a rate refusal
 * asks {@link isRateRefusal} rather than naming the code itself, so a refusal added later joins here
 * without anybody having to remember the screens that read it.</p>
 */
export const RATE_REFUSALS: ReadonlySet<string> = new Set([
  'ExchangeRate.Query.GoldRateUnavailable',
]);

/** Whether this failure is one a fresh rate could get past. */
export function isRateRefusal(code: string | undefined): boolean {
  return code !== undefined && RATE_REFUSALS.has(code);
}

/**
 * What the figure in the rate box declares: itself — or nothing, when the box is empty or holds a
 * zero.
 *
 * <p><b>A typed 0 is no rate at all.</b> Nothing is worth zero a gram, so a zero in the box is read
 * exactly as an empty box is: no rate in force, nothing declared on the fiş, and "Tamamla" still
 * waiting for the one figure it lacks.</p>
 *
 * <p><b>Read, not prevented.</b> The box used to be told a least of ₺0,01, and PrimeNG's number box
 * enforces a bound by moving the figure: as focus left it, a typed 0 became ₺0,01 — a rate the fiş
 * could be sealed at, stamped `Entered`, that nobody typed. The box now takes a zero as it takes
 * any figure and goes on showing it; what a zero means is said here, once, and everything that
 * reads the typed figure asks this — the rate in force, the warning beside the last known rate,
 * and the entry the till's command declares.</p>
 */
export function declaredRate(typed: number | null): number | null {
  return typed !== null && typed > 0 ? typed : null;
}

/**
 * What is left of a rate lock, as `m:ss` — "9:30", "0:07" — and never below zero.
 *
 * <p>Rounded up to the whole second: a second that has started is a second still left, so the
 * read-out says 0:01 until the lock is really out rather than 0:00 for the length of one.</p>
 */
export function formatCountdown(msLeft: number): string {
  const seconds = Math.max(0, Math.ceil(msLeft / 1_000));

  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
}

/**
 * The fiş's has altın rate: a quiet read-out while a rate is in force, a required input the instant
 * none is — and quiet again, never the alarm, for the moment in between where the server simply has
 * not answered yet (first mount, or a currency switch still in flight). See `needsInput`.
 *
 * <p><b>The rate the fiş will be sealed at.</b> It asks the counter-rate endpoint, which answers off
 * the same reading the completing handler seals from: the market's, and under the basket's rate lock
 * the lock's own copy of it. Never the tenant's own has fiyatı — that figure counts what the tenant
 * holds and seals no fiş, so the read-out a residual in grams is said from has no branch for it.</p>
 *
 * <p><b>The one place a person types a rate.</b> A fiş's profit is the has that came in less the has
 * that went out, and every money line on it is turned into has at this rate; with the feed down the
 * backend will not guess one, so the counter types it rather than stall a sale with a customer
 * waiting. Nothing else in the app asks for a rate — a drawer movement or a cari collection is not a
 * trade and has nothing to value — so this lives with its only consumer, the POS screen.</p>
 *
 * <p><b>The rate in force never reaches the declaration.</b> `enteredRate` carries what a person
 * typed and nothing else; the read-out draws `boardRate()` internally. The two used to be one model,
 * and that conflation is what let a healthy screen post the feed's own number back as a
 * <i>declaration</i>: with the server's freshness window lapsed but the client still holding what it
 * fetched on mount, the handler found no feed rate, fell back to the client's figure and stamped it
 * `Entered` — on a number nobody typed, with no input ever shown. The design refused exactly that
 * ("o zaman kimsenin yazmadığı bir rakam Entered diye kaydedilirdi"). Gating the send on the input
 * being visible would only have <i>checked</i> that bug; a model that cannot hold the board's figure
 * makes it unrepresentable.</p>
 *
 * <p><b>Everything it knows goes up, and nothing is written down into it.</b> What was typed
 * (`enteredRateChange`), the rate in force (`rateInForceChange`) and the lock that one was read on
 * (`rateReadOnChange`) are outputs, because the parent must never write any of them: a typed figure
 * is cleared by state only this component holds — see `enteredRate` — and which rate the fiş will be
 * sealed at is derived from that same state. The POS keeps the typed figure in a signal of its own,
 * the one the complete command reads, and reads the rate in force to preview a residual in grams
 * and to know the fiş can be sealed at all — never to declare it.</p>
 *
 * <p><b>Outputs, and not signals the parent reads through a view query.</b> All three read
 * {@link currency}, which is required, so read off this component they throw `NG0950` until its
 * inputs are bound — measured: with the till's button drawn above the rate, the sale screen did
 * not draw at all, and nothing but the order of two lines in a template stood in the way. An
 * output arrives a flush later whatever the order, and that is why this shape stays.</p>
 */
@Component({
  selector: 'app-pure-gold-rate',
  imports: [
    ButtonDirective,
    FormsModule,
    FloatLabel,
    InputNumber,
    Message,
    NgTemplateOutlet,
    SettlementPipe,
  ],
  templateUrl: './pure-gold-rate.html',
  // `flex flex-col gap-1`, not `contents`: unlike VaultContents this component draws its own rows —
  // the warning banner, the input, the caption — and owns the vertical rhythm between them.
  host: { class: 'flex flex-col gap-1' },
})
export class PureGoldRate {
  private readonly valuations = inject(ValuationsService);
  private readonly language = inject(LanguageManager);
  protected readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  /** The document's currency — TRY, USD or EUR. What the rate itself is denominated in. */
  readonly currency = input.required<DisplayCurrency>();

  /**
   * Prefix for this instance's DOM ids, so the input's `<label for>` — which on a phone *is* the
   * float-label's tap target — can never point at another control's field.
   */
  readonly idPrefix = input('pureGoldRate');

  /**
   * The basket's rate lock as this row is shown it — `SaleDraft.rateLock`, handed on as it is, and
   * no more of it than the row uses: the lock held ({@link rateLockId}), when it stops being sent
   * ({@link lockDeadline}), whether its time is up ({@link lockExpired}), and where to say that
   * the server no longer knows it.
   *
   * <p><b>One object of signals, not three values and an output.</b> The three were bound one by
   * one off the same holder, and the refusal left this row as an output for the screen to carry
   * back to that holder — the row was already looking at what it had to tell. Read where the lock
   * stands, they are also never a pass behind it: the rate is asked on a new lock as the basket
   * takes it, not as the screen next gets round to saying so.</p>
   */
  readonly lock = input.required<ReadOutLock>();

  /**
   * The rate lock the basket holds — live or lapsed — or null while it holds none.
   *
   * <p>With one, the rate is asked <i>on it</i>: the figure drawn is the snapshot's, the one every
   * price in the basket was worked out from and the one the fiş will be sealed at, however far the
   * market has moved since. Without one it is the rate of this moment, as it always was.</p>
   *
   * <p><b>The held id, lapsed or not.</b> A lock running out changes nothing here: swapping to the
   * live rate at that instant would be a request made by a clock, and a clock only turns what the
   * screen says. That holds over an empty basket too — the request is keyed on this id and the
   * currency and on nothing else, so neither the lapse nor the last line leaving asks anything.
   * The basket's next rate arrives with its next lock.</p>
   *
   * <p><b>A lapsed lock is renewed by a tap, and this row offers it whenever the screen does
   * not</b> — see {@link offersRenewal}.</p>
   *
   * <p><b>A lock opened in the feed's silence is silent too.</b> Its snapshot holds no rate, so this
   * goes on asking the counter for one, and the figure they typed stands for as long as the lock
   * does. See {@link enteredRate} for what does clear it.</p>
   *
   * <p><b>And it stays silent after the feed is back</b> — the snapshot does not change. So the
   * input carries the same caption, time left and "Kuru yenile" the read-out does: one tap takes a
   * new lock, and that one has the rate. A renewal that finds the feed still silent changes nothing
   * here, and the typed figure stands.</p>
   */
  protected readonly rateLockId = computed(() => this.lock().id());

  /** When the held lock stops being sent, on this device's clock; null while none is held. */
  private readonly lockDeadline = computed(() => this.lock().deadline());

  /** The held lock is past that moment, or the server said so first. */
  protected readonly lockExpired = computed(() => this.lock().expired());

  /**
   * The screen is offering the renewal itself: "Kur eskidi · Kuru yenile" stands where "Tamamla"
   * was. This row then leaves the renewal to it — two controls for one act, a thumb apart, would
   * be one too many.
   *
   * <p>At the till that is `RateRenewalFlow.mustRenew`, the signal that row is drawn from: a
   * lapsed lock under a basket with lines in it, or a renewal's question gone void over a lock
   * that is still counting down — there the time left stays in this row and the control beside it
   * goes. A lapsed lock over an <i>empty</i> basket is nobody's to offer there — nothing is stale
   * — so it is renewed from here: see {@link offersRenewal}.</p>
   */
  readonly screenOffersRenewal = input(false);

  /** A renewal is in flight: the action spins and cannot be pressed twice. */
  readonly renewing = input(false);

  /**
   * A renewal may not be asked right now — a fiş is being sealed on this lock. The action is
   * greyed without spinning: nothing of its own is in flight, and enabled it was a tap that did
   * nothing.
   */
  readonly renewBlocked = input(false);

  /**
   * The seller asked for a new rate. The parent renews: re-pricing a basket is not this control's
   * to do, and it has no basket.
   */
  readonly renewRequested = output<void>();

  /** A lock is counting down: one is held, and its time is not up. */
  private readonly counting = computed(() => this.lockDeadline() !== null && !this.lockExpired());

  /**
   * This device's clock as the countdown reads it: taken as a count starts, and again once a second
   * for as long as it runs — see the constructor. It turns what the screen says and asks the server
   * nothing.
   *
   * <p><b>A linked signal, so a count's first figure is worked out from the moment it starts.</b>
   * Nothing ticks while no lock is counting down, so the last reading may be hours old by the time
   * an afternoon's basket takes its lock; re-read off {@link counting}, the first frame of a count
   * is already right, without waiting for a tick.</p>
   */
  private readonly now = linkedSignal({ source: this.counting, computation: () => Date.now() });

  /** What is left of the held lock, or null: none held, or it has lapsed. */
  protected readonly timeLeft = computed(() => {
    const deadline = this.lockDeadline();

    return deadline === null || this.lockExpired() ? null : formatCountdown(deadline - this.now());
  });

  /**
   * Whether "Kuru yenile" is drawn in this row: a lock is held, and the screen is not offering to
   * renew it itself.
   *
   * <p><b>Not tied to the count.</b> It used to go with the time left, on the grounds that once a
   * lock lapses the screen's own "Kuru yenile" takes over — which it does only over lines. An empty
   * basket's lapsed lock was left as a muted "Sepet kuru", or as "Kur beslemesi yok" in an outage,
   * with nothing to tap. The row keeps the lock it was handed and offers the tap itself; the tap
   * is the renewal either way, and on an empty basket it opens a new lock and installs nothing.</p>
   */
  protected readonly offersRenewal = computed(
    () => this.rateLockId() !== null && !this.screenOffersRenewal(),
  );

  /** "Sepet kuru" while the figure is a lock's, "İşlem kuru" while it is the moment's. */
  protected readonly captionKey = computed(() =>
    this.rateLockId() === null ? 'rate.transaction' : 'rate.basket',
  );

  /**
   * The figure a person typed at this counter, and nothing else. `null` whenever nobody has —
   * including every moment a rate is in force, which is most of them.
   *
   * <p>This is what the POS puts on the wire, as the fiş command's `enteredPureGoldRates` entry.
   * It is never seeded from the board and never seeded from history: the last-known figure and its
   * age are drawn as a muted caption under the input, worded as history ("Son bilinen: …"), so that
   * confirming a stale number stays a deliberate act rather than a field the counter tabs past. See
   * the class docblock for what the old two-meaning model cost.</p>
   *
   * <p><b>The box's own value, a typed 0 included</b> — and a zero is no rate. Whoever reads this
   * for a rate reads it through {@link declaredRate}, here and at the till.</p>
   *
   * <p><b>A typed figure belongs to one currency and to one silence, and those two are the whole
   * of what clears it</b> — which is why this is linked to them rather than a signal emptied from
   * an effect: the figure is gone in the same breath its reason is, with no pass in between where
   * the old one can still be read.</p>
   *
   * <p>`currency`: a rate typed for lira is not the dollar's, and the field would otherwise carry
   * it across the switch on a control that no longer says which currency it means.</p>
   *
   * <p>`boardRate`, and non-null is what matters: the moment a rate is in force it is the only
   * authority — the server ignores a declared figure outright — so a number typed during the
   * outage is history, not this write's rate. Leaving it would also let a feed that goes quiet
   * again a minute later re-arm the submit button on a figure nobody has looked at since.</p>
   *
   * <p><b>Not an input.</b> Only the box below writes it; the parent is told through
   * {@link enteredRateChange} and has no way to put a figure in — see the class docblock.</p>
   */
  protected readonly enteredRate = linkedSignal({
    source: () => ({ currency: this.currency(), boardRate: this.boardRate() }),
    computation: (): number | null => null,
  });

  /** {@link enteredRate}, for the parent: the one figure the complete command may declare. */
  readonly enteredRateChange = outputFromObservable(toObservable(this.enteredRate));

  /** The rate somebody typed, or null: the box is empty, or holds a zero — {@link declaredRate}. */
  private readonly typedRate = computed(() => declaredRate(this.enteredRate()));

  /** Keeps "Son bilinen: … dakika önce" counting forward while this sits open through a sale. */
  private readonly tick = injectMinuteTick();

  private readonly quote = rxResource({
    params: (): GetCounterRateParams => ({
      Metal: 'Gold',
      Currency: this.currency(),
      RateLockId: this.rateLockId() ?? undefined,
    }),
    stream: ({ params }) =>
      this.valuations.getCounterRate(params).pipe(
        // The server no longer knows the lock this rate was asked on: the lock is told, and marks
        // itself lapsed.
        reportingRefusal<CounterRateDto>((id) => this.lock().refuse(id), params.RateLockId),
        map((dto): CounterRateAnswer => ({
          dto,
          currency: params.Currency,
          rateLockId: params.RateLockId ?? null,
        })),
      ),
  });

  /** The last answer, still on hand while the next one is asked — see {@link quoted}. */
  private readonly held = heldValue(this.quote);

  /**
   * The answer on hand for this currency, with the lock it was read on — or `null` while there is
   * none. What {@link quoted} and {@link rateReadOn} both read, so the figure and the lock it is
   * said to belong to are never two different answers.
   */
  private readonly answer = computed(() => {
    const held = this.held();

    return held !== undefined && held.currency === this.currency() ? held : null;
  });

  /**
   * The server's answer for this currency, or `null` while there is none: the first ask still in
   * flight, or a failure.
   *
   * <p><b>Held through the next ask.</b> The basket's lock arriving re-asks the rate on it, and by
   * Angular's count that is a fresh request, which carries no value while it is out. Read straight
   * off the resource, the rate in force went to nothing for that moment — "Tamamla" greyed, the gram
   * preview blanked — and in the feed's silence the input the counter was typing in was torn out and
   * put back. `heldValue` keeps the previous answer until the new one lands; a failure still reads as
   * none.</p>
   *
   * <p><b>Only for the money it was asked in.</b> A lira rate must never stand in for the dollar's
   * while the dollar's is fetched, so each answer is tagged and one for another currency is not an
   * answer.</p>
   *
   * <p><b>Shown through the next ask, and sealed on by nobody.</b> For the length of that request
   * the figure here is the reading before the lock's own, and a fiş sent then would go out on the
   * new lock at a rate this row has not shown yet. The answer is tagged with its lock as well, and
   * the parent is told which one the figure belongs to — {@link rateReadOn}.</p>
   */
  private readonly quoted = computed(() => this.answer()?.dto ?? null);

  /**
   * Whether the <b>first</b> answer for this currency is still in flight. Angular draws that line
   * itself: `status()` is `'loading'` only while `extRequest.reload === 0`, which is a fresh request
   * — a first mount, a currency switch, or the basket's lock arriving — and `'reloading'` for every
   * `reload()` after it.
   *
   * <p><b>Not `isLoading() && !hasValue()`.</b> That reads correctly for a refresh over a resolved
   * answer and wrongly for a refresh over a <i>failed</i> one: reloading from `'error'` is allowed,
   * `isLoading()` covers `'reloading'`, and `hasValue()` stays false while the error stands — so both
   * terms were true and the template flipped out of `needsInput` into "Kur alınıyor…" for the length
   * of every failed request. That tears the `<p-inputnumber>` out of the DOM once a minute, taking
   * focus and the phone's keyboard with it, mid-sale, on the one screen this exists for. The typed
   * figure survived in the model; the interruption is the defect.</p>
   *
   * <p><b>And not while an answer for this currency is still on hand.</b> A lock arriving is a fresh
   * request, but there is a figure to keep showing through it ({@link quoted}) — the same
   * interruption, by another door.</p>
   */
  protected readonly isLoading = computed(
    () => this.quote.status() === 'loading' && this.quoted() === null,
  );

  /**
   * The rate in force once the server has genuinely answered — the market's, or the copy of it the
   * basket's lock holds — and `null` otherwise. The read-out renders this; it never reaches
   * `enteredRate`.
   */
  protected readonly boardRate = computed(() => this.quoted()?.gramRate ?? null);

  /**
   * Whether the screen must show the required-input state right now.
   *
   * <p>`needsEntry` alone is true for the entire first fetch too, since `quoted()` reads `null`
   * until the first response lands — see {@link quoted}. Gated here on `isLoading()` so that window
   * renders as quiet rather than as the outage banner: mounting on a slow connection, or switching
   * currency while the new rate is in flight, would otherwise flash the warning and a required field
   * on every open. That is how a counter learns to ignore the one banner that matters.</p>
   */
  protected readonly needsInput = computed(() => !this.isLoading() && needsEntry(this.quoted()));

  /**
   * The rate the fiş will be sealed at: the one in force, or in its absence the one somebody typed —
   * the server's own order. `null` while neither exists.
   *
   * <p>Read as "none" through the first fetch, which is what keeps the complete button disabled until
   * the screen knows what rate the fiş will carry rather than letting the tap discover it.</p>
   */
  private readonly rateInForce = computed(() => this.boardRate() ?? this.typedRate());

  /** {@link rateInForce}, for the parent. See the class docblock for why it is an output. */
  readonly rateInForceChange = outputFromObservable(toObservable(this.rateInForce));

  /**
   * The rate lock the rate in force was read on — null for one read on no lock, and `undefined`
   * while nothing has been read at all.
   *
   * <p><b>Not always the lock this row is handed.</b> The figure on hand is held through the next
   * ask ({@link quoted}), so for the length of a request after the basket takes a lock — its
   * first, or a renewed one — the rate in force is still the reading before: the moment's, or the
   * lock's before it. The fiş would be sealed on the new lock, and the has figure on it would not
   * be the one on screen.</p>
   *
   * <p><b>With no figure on hand and an ask still out, nothing has been read yet</b> — and that is
   * `undefined`, which is no lock's id and is not "no lock" either. A rate can be in force all
   * the same: one typed after an earlier read failed stays in the model while the basket's new
   * lock is asked for its own. Said to be that lock's, the typed figure let "Tamamla" through
   * under "Kur alınıyor…", and the fiş was sealed at the lock's rate with a gram figure worked out
   * from another. It cannot stick: an ask in flight ends as an answer or as a failure.</p>
   *
   * <p><b>Once the ask has failed, it is the lock this row is handed.</b> Whatever is in force then
   * — a rate typed in the box, or nothing — was read on no other lock, and the parent must not be
   * left waiting for an answer that is not coming. A failed ask has its own way through, the
   * box.</p>
   */
  private readonly rateReadOn = computed(() => {
    const answer = this.answer();

    if (answer !== null) return answer.rateLockId;

    return this.quote.isLoading() ? undefined : this.rateLockId();
  });

  /**
   * {@link rateReadOn}, for the parent: what it holds "Tamamla" on until the figure on screen is
   * the one the fiş would be sealed at — `SaleDraft.sealsAtRateReadOn`. An output for
   * {@link rateInForceChange}'s reason: only this component knows which reading it is showing.
   */
  readonly rateReadOnChange = outputFromObservable(toObservable(this.rateReadOn));

  /**
   * Asks again, for a parent whose write was just refused because nothing could price it.
   *
   * <p>The rate is fetched when {@link currency} changes and at no other time, so a screen drawn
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
    const entered = this.typedRate();
    if (entered === null) return null;

    const percent = deviationPercent(this.quoted()?.lastKnown ?? null, entered);
    return percent !== null && percent >= DEVIATION_WARNING_PERCENT ? percent : null;
  });

  constructor() {
    // The countdown's clock: once a second while a lock is counting down, and no timer at all
    // otherwise. A till sits open all day with an empty basket, and one whose lock has lapsed has
    // nothing left to count.
    tickWhile(this.counting, 1_000, () => this.now.set(Date.now()));
  }
}
