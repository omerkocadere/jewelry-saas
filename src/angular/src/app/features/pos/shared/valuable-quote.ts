import { computed, effect, inject, signal, untracked, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  DisplayCurrency,
  Karat,
  SettlementUnit,
  ValuableKind,
  ValuationDto,
  ValuationSide,
  ValueValuableParams,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { suppressErrors } from '@core/interceptors';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import { failedAsk } from './failed-ask';
import type { LineLock } from './sale-draft';
import { tap } from 'rxjs/operators';
import {
  isPricedAtPar,
  isSameValuable,
  needsCoin,
  needsCurrency,
  valuableRefOf,
  type ValuableRef,
} from '@shared/valuables/valuable';

/** What identifies the valuable being priced. Each one a signal: all of them move while a dialog is open. */
export interface ValuableQuoteParams {
  /** Whether the dialog is on screen. A closed one asks for nothing — the POS keeps both mounted. */
  readonly visible: Signal<boolean>;
  readonly kind: Signal<ValuableKind>;
  readonly currency: Signal<SettlementUnit>;
  readonly purity: Signal<Karat>;
  readonly goldCoinId: Signal<number | null>;
  /** Which way the metal is moving: the tenant sells an item and buys a tender. */
  readonly side: ValuationSide;
  /** The currency the document is written in. */
  readonly quoteIn: Signal<DisplayCurrency>;

  /**
   * The basket's rate lock as this dialog is shown it — `SaleDraft.lineLock`, handed on whole. One
   * object of signals read live, for the reason the dialogs' own `lock` input gives: three values
   * unpacked on the way here were a pass behind, and each dialog unpacked them for itself.
   *
   * <p><b>`id` — no lock, no quote.</b> The basket's live lock under lines, and over an empty
   * basket only one this dialog asked for; null while there is none to price on — none asked for
   * yet, one on its way, or one that has lapsed. A price read off the market of this moment would
   * go into a basket that is sealed on another snapshot, which is the mismatch the lock exists to
   * end. The dialog waits; the seller can still type a price.</p>
   *
   * <p><b>`opening` — what tells a wait from an outage</b> while `id` is null. With an open in
   * flight the price is coming, and the dialog says it is being fetched — see
   * {@link ValuableQuote.isQuoting}. With none, nothing is coming.</p>
   *
   * <p><b>`expired` — the rate has to be renewed before this dialog is priced</b>: the lock it is
   * shown has run out, or — under lines — the basket's own would not open. The other reason `id`
   * is null, and not an outage either: there was a rate and its time is up. The dialog says that
   * rather than asking for a price typed by hand — see {@link ValuableQuote.isLapsed}. Not
   * `SaleDraft.rateStale` alone: that is false on an empty basket whatever its lock says, so a
   * dialog left open on one through the lapse would be told there was no rate. What the dialog is
   * priced on is the lock it is shown.</p>
   *
   * <p><b>`need()` — told that a price is wanted and this dialog has been shown no lock to ask it
   * on, with none on its way</b>: the till's way of being asked for one. A dialog takes the lock
   * as it opens only when what it opens on needs a price (`opensOnAQuote`); one opened on the
   * fiş's own money takes none. Turned to dollars afterwards, its quote would wait on a lock
   * nobody had asked for. Only this file knows the moment a price starts being wanted, so it is
   * said from here — once per thing wanted, see {@link injectValuableQuote} — and once more for
   * each tap on the retry a lock that would not open is said with ({@link ValuableQuote.retry}).
   * Which lock, and whether one may be taken at all, is the basket's to say
   * (`SaleDraft.lockForOpenLine`): an empty basket takes a new one, whatever it was left holding,
   * and a basket whose own has lapsed under its lines takes none until the rate is renewed. That
   * is why it is told over a lapsed lock too — the quote cannot tell those two baskets apart.</p>
   *
   * <p><b>`refuse(id)` — told when the server no longer knows the lock a quote was asked on.</b></p>
   */
  readonly lock: Signal<LineLock>;
}

/** A row already in the basket, as far as its label goes: what it is, and the label it carries. */
export interface LabelledLine {
  /** Null for a barcoded piece, which is never what a valuable's dialog opens on. */
  readonly valuable: ValuableRef | null;
  readonly labelPrice: number | null;
}

/**
 * The price field the quote fills in.
 *
 * <p>Handed in rather than returned so the whole rule — fill while untouched, pin par money over a
 * touched field — stays in one place. Both dialogs had their own copy of it, and the copy is where a
 * negotiated price gets silently overwritten.</p>
 */
export interface UnitPriceField {
  /**
   * What is in the field right now.
   *
   * <p>Read so the par-money pin can notice the field being reset under it. Both dialogs hold their
   * draft in a `linkedSignal` keyed on `{visible, kind}`, so every open re-seeds the price to null —
   * and `pricedAtPar` does not change when a lira dialog is closed and opened on lira again. The pin
   * fired once, at construction, and never again: opening the cash dialog on the tenant's own currency
   * gave a hidden price of null, a line total of 0,00 and a dead "Satırı ekle". It is the commonest
   * row on the counter.</p>
   */
  readonly value: Signal<number | null>;

  /** True once the seller has typed in it. A late quote must not wipe a number they negotiated. */
  readonly dirty: Signal<boolean>;
  readonly set: (price: number | null) => void;
}

export interface ValuableQuote {
  /** The market figure behind the price, or null when nothing quotes this valuable. */
  readonly rate: Signal<number | null>;
  /**
   * No answer on screen yet, and one is on its way — a selection's one fetch, or the wait for the
   * basket's lock before that fetch can go out. To the seller they are one wait.
   */
  readonly isQuoting: Signal<boolean>;
  /**
   * The lock this dialog is priced on has run out, and no other is on its way: no price is asked,
   * and none is coming until one is taken.
   *
   * <p><b>Its own reading.</b> Not "no rate" — that sentence asks for a price typed by hand, which
   * is right when the feed is silent and wrong when a lock has merely run out. And never together
   * with {@link isQuoting}: a new lock on its way is a wait, whatever the one before it did — the
   * holder keeps a lapsed lock until its replacement lands, and a dialog opening on an empty basket
   * that still holds one would otherwise say "Kur eskidi" for the length of every such open.</p>
   *
   * <p>A line already in the dialog may still be saved at the price it shows — it was quoted on the
   * basket's own lock, and a renewal reads every line again.</p>
   */
  readonly isLapsed: Signal<boolean>;
  /**
   * The price on screen could not be read: its request failed — a dropped connection, a 500 — or
   * the lock it would be asked on would not open, so that no request was ever sent.
   *
   * <p><b>Its own reading, like {@link isLapsed}.</b> Not "no rate": that sentence asks for a price
   * typed by hand, and a seller who obeys it saves a line with no label — one a rate renewal never
   * moves — when a second ask would have priced it. Nothing asks again on a clock, so the dialog
   * says the price could not be read and offers {@link retry} beside it. The price box stays the
   * seller's to type in all the same.</p>
   *
   * <p><b>The lock is the commoner of the two.</b> A quote is never sent without a lock, so a
   * connection that is down when a first line is priced fails the lock, and the quote has nothing
   * to fail. "No rate" is left for the one case it is true of: the server answered, and nothing
   * quotes this valuable.</p>
   *
   * <p>A failed request stays said while its retry is on its way and clears when one lands, and it
   * belongs to the question it was about: another valuable, or another lock, has not failed. A
   * lock that would not open stops being said the moment another is on its way — that is a wait,
   * like any lock on its way.</p>
   */
  readonly failed: Signal<boolean>;
  /**
   * Asks again for whatever failed — the question, on the same lock, or the lock itself
   * (`LineLock.need`). The seller's tap, never a timer's.
   */
  retry(): void;
  /** Money already in the document's own currency — no rate, so no price to show. */
  readonly pricedAtPar: Signal<boolean>;
  /**
   * What the whole line comes to at the tenant's own rates — "bu hurdanın standart alış değeri
   * 10.374,00 ₺".
   *
   * <p>The server has always sent this beside the unit price and it was dropped on the floor. It is
   * the figure a seller negotiates against; without it on screen the seller is arguing from a
   * per-gram price and doing the multiplication in their head.</p>
   *
   * <p>Quoted for a quantity of 1, so a caller multiplies by its own. Asking per keystroke would
   * refetch on every digit of the weight.</p>
   */
  readonly standardUnitPrice: Signal<number | null>;

  /**
   * The label a line saved now leaves the dialog with: what the tenant itself asks, or pays, for one
   * unit of it on the basket's rate lock — whatever price is in the box beside it.
   *
   * <p><b>Decided here, once, for both dialogs</b>, because a rate renewal reads it off every line:
   * one still standing at its label moves to the new one, and one somebody argued is left alone. A
   * label that depended on when a request happened to land would turn a price nobody argued into
   * one a renewal never touches.</p>
   *
   * <p>Money in the fiş's own currency has none: its price is its face. Anything else carries the
   * answer to the question on screen — the answer the price field was filled from, so the figure
   * and its label are never two different readings. With no answer on hand, a row being corrected
   * keeps the label it came in with for as long as it is still the same valuable: opened to change
   * a quantity and saved before the quote lands, it was never argued. And a line nothing has
   * answered for — a new one, or a row changed to another valuable — has none.</p>
   *
   * @param edited The row the dialog was opened to correct, or null while a new one is built.
   */
  readonly labelOnSave: (edited: LabelledLine | null) => number | null;
}

/**
 * The question asked for one unit of a valuable, on a rate lock.
 *
 * <p>One spelling of it, because two callers ask: a line dialog while the line is being built, and
 * a rate renewal for every line already in the basket. Asked differently, the same çeyrek would
 * have one tenant price in its dialog and another when the rate was renewed.</p>
 *
 * <p>Always for a quantity of 1, so the caller multiplies by its own — asking per keystroke would
 * refetch on every digit of a weight.</p>
 */
export function valuableQuery(
  ref: ValuableRef,
  side: ValuationSide,
  quoteIn: DisplayCurrency,
  rateLockId: string,
): ValueValuableParams {
  const { kind, currency, purity, goldCoinId } = ref;

  return {
    Kind: kind,
    Currency: needsCurrency(kind) ? (currency ?? undefined) : undefined,
    // Numeric on the query string: query binding goes through `Enum.TryParse`, not the JSON
    // converter, so it wants "22" where every response body says "22K" — see `Karat.cs`.
    Purity: needsCurrency(kind) || needsCoin(kind) ? undefined : toKaratQueryValue(purity),
    GoldCoinId: needsCoin(kind) ? (goldCoinId ?? undefined) : undefined,
    Quantity: 1,
    Side: side,
    QuoteIn: quoteIn,
    RateLockId: rateLockId,
  };
}

/** What one rate lock has answered so far, by question — see {@link injectValuableQuote}. */
interface LockAnswers {
  readonly rateLockId: string | undefined;
  readonly byQuestion: ReadonlyMap<string, ValuationDto>;
}

/**
 * A question as a key, whatever lock it is asked on: {@link valuableQuery} spells one question one
 * way. The lock is not part of it — {@link LockAnswers} is one lock's answers, and says whose.
 */
function questionKey(query: ValueValuableParams): string {
  return JSON.stringify({ ...query, RateLockId: undefined });
}

/**
 * Prices a valuable while a dialog is open, on the basket's rate lock.
 *
 * <p>Everything the two POS dialogs used to hold twice: the request that identifies the valuable,
 * the par-money rule, and the effect that fills the price without ever overwriting a negotiated
 * one. What actually differs between the two — which side of the trade, what the line becomes —
 * stays in the dialogs.</p>
 *
 * <p><b>Asked once per question per lock, and never by a clock.</b> A quote used to be asked again
 * every fifteen seconds while its dialog stayed open, and again each time the dialog opened. On a
 * rate lock every answer to one question is the same figure, so the answer a lock has given is
 * kept for as long as that lock is the basket's: the dialog opened again on the same çeyrek, or a
 * coin picked a second time, asks nothing and shows its figure at once. All a re-ask could find was
 * a lock the server had given up early — and the next request that carries the lock finds that
 * anyway: another question's quote, a scan, a tray's board, the fiş.</p>
 *
 * <p><b>A question whose ask failed has no answer to keep</b>, and says so ({@link
 * ValuableQuote.failed}). It is asked again by a tap: the retry beside that sentence, the dialog
 * next opening, or the selection coming back to it.</p>
 *
 * <p><b>A lock that would not open is said the same way</b>, and is the commoner failure: with no
 * lock no question is sent at all. The retry beside it asks the till for the lock again
 * (`LineLock.need`), and the lock landing asks the question.</p>
 *
 * <p><b>A failure is the dialog's to say, not a toast's</b>, so the request claims its own errors:
 * said by the interceptor as well, one failure would reach the seller twice. A lock the server no
 * longer knows is told to the till (`LineLock.refuse`) and reads as lapsed.</p>
 *
 * <p>Call from an injection context (a field initializer).</p>
 */
export function injectValuableQuote(
  params: ValuableQuoteParams,
  unitPrice: UnitPriceField,
): ValuableQuote {
  const valuations = inject(ValuationsService);

  const pricedAtPar = computed(() =>
    isPricedAtPar(params.kind(), params.currency(), params.quoteIn()),
  );

  // Only the fields that identify the valuable, with an `equal` that compares them by value. Reading
  // a whole draft object here is a feedback loop, not merely a waste: it is a new object on every
  // keystroke, the effect below writes the price into it, and that write would re-trigger the
  // request, which writes again.
  const asset = computed(
    () => ({
      kind: params.kind(),
      currency: params.currency(),
      purity: params.purity(),
      goldCoinId: params.goldCoinId(),
    }),
    { equal: isSameValuable },
  );

  // What a price is wanted for, whatever lock there is to ask it on — or undefined while none is.
  // Apart from the question below because the two can differ: a dialog open on a çeyrek whose lock
  // is still on its way wants a price and cannot ask for one yet, and that is a wait (`isQuoting`).
  const wanted = computed(() => {
    if (!params.visible()) return undefined;

    // A lira against a lira is 1, every time. Asking the server was a round trip per open on the
    // commonest line there is, for an answer arithmetic already has.
    if (pricedAtPar()) return undefined;

    const valuable = asset();

    // A coin nobody has picked yet has no price. Returning undefined is what keeps the request from
    // going out at all — a null parameter is a valid value and would be sent.
    if (needsCoin(valuable.kind) && valuable.goldCoinId === null) return undefined;

    return valuable;
  });

  // A price wanted with no lock to ask it on asks the till for the lock — see
  // `ValuableQuoteParams.lock`.
  //
  // Told once per thing wanted: as the dialog opens on it, and as the selection turns to it. Only
  // `wanted` is tracked, and that is the point. Nothing is said again because the lock's own state
  // moved — an open that failed has been reported, and asking again as `opening` fell back
  // would be a request loop against a server already refusing — and nothing is said by a clock: a
  // lock running out changes nothing that is wanted.
  //
  // A dialog that quotes as it opens has had its lock asked for by the till — a new one, on an
  // empty basket. That one is on its way by the time this runs, and nothing is said.
  effect(() => {
    if (wanted() === undefined) return;

    untracked(() => {
      const lock = params.lock();

      if (lock.id() === null && !lock.opening()) lock.need();
    });
  });

  // The question on screen, or undefined while there is none: what is wanted, on the lock the
  // basket holds live. The same object until something it reads changes, and another one the
  // moment anything does — the dialog opening again included.
  const question = computed((): ValueValuableParams | undefined => {
    const valuable = wanted();
    if (valuable === undefined) return undefined;

    // No live lock, no quote — see `ValuableQuoteParams.lock`.
    const rateLockId = params.lock().id();
    if (rateLockId === null) return undefined;

    return valuableQuery(valuable, params.side, params.quoteIn(), rateLockId);
  });

  // Which question's last finished ask failed, written as an ask finishes — see `failedAsk`.
  const asks = failedAsk<ValueValuableParams>();

  // Every answer the basket's lock has given this dialog. One lock's at a time: an answer belongs
  // to the lock it was read on, and the first one read on another lock starts over.
  const answers = signal<LockAnswers>({ rateLockId: undefined, byQuestion: new Map() });

  const remember = (asked: ValueValuableParams, answer: ValuationDto): void =>
    answers.update((held) => ({
      rateLockId: asked.RateLockId,
      byQuestion: new Map([
        ...(held.rateLockId === asked.RateLockId ? held.byQuestion : []),
        [questionKey(asked), answer],
      ]),
    }));

  /**
   * The answer to the question on screen, or null while that question has none — it is still
   * out, or its request failed.
   *
   * <p><b>The one answer everything else reads.</b> The price field is filled from it, the rate and
   * the standard price beside the field are drawn from it, and the label a line is saved with is
   * taken from it — so the figure in the box and the label it leaves with can never be two
   * different readings.</p>
   *
   * <p><b>Looked up for the question on screen, on the lock the basket holds.</b> Another valuable
   * has its own answer or none; the figure that answered the one before it is never read as its
   * own — left in the field it would be saved, a yarım at the çeyrek's price. And an answer read
   * on a lock the basket has left is no answer at all: with no live lock there is no question, and
   * another lock's question finds nothing kept under it.</p>
   */
  const quoted = computed((): ValuationDto | null => {
    const asked = question();
    const onLock = answers();

    return asked === undefined || onLock.rateLockId !== asked.RateLockId
      ? null
      : (onLock.byQuestion.get(questionKey(asked)) ?? null);
  });

  // The request, and nothing else: its answer goes into `answers` as it arrives, and is read from
  // there. Asked only for a question this lock has not answered — which leaves the resource with
  // nothing to ask the moment it has.
  const quote = rxResource({
    params: () => (quoted() === null ? question() : undefined),
    stream: ({ params: query }) =>
      valuations.valueValuable(query, suppressErrors()).pipe(
        reportingRefusal<ValuationDto>((id) => params.lock().refuse(id), query.RateLockId),
        asks.following(query),
        tap((answer) => remember(query, answer)),
      ),
  });

  // A verdict is about one question. A retry asks that very one again, so it goes on reading as
  // failed until the retry lands; another valuable, another lock, or the dialog opened again is
  // another question, and has not failed.
  const askFailed = computed(() => asks.isOf(question()));

  // A price is wanted and there is no lock to ask it on: none shown, none on its way, and none
  // that ran out. A lock was asked for — by the till as the dialog opened, or from here as the
  // selection turned — and it would not open. Read off the lock's state as it stands, with
  // nothing remembered: the next lock on its way ends it.
  const lockFailed = computed(() => {
    const lock = params.lock();

    return wanted() !== undefined && lock.id() === null && !lock.opening() && !lock.expired();
  });

  // Either way the price could not be read, and the seller is offered the same retry.
  const failed = computed(() => lockFailed() || askFailed());

  // Fills the price field: an effect, and the one place here that writes state from one.
  //
  // The rule turns on whether the field has been argued, which is the form's own state of the very
  // field being filled — and a form's state cannot be read while its model is being derived, since
  // the form reads that model to know its fields. So "the feed's figure until a person types" has
  // no spelling as a derived value; it follows the model from outside. What keeps it honest is the
  // shape: every read that should bring it back is tracked and named below, and both writes sit
  // under `untracked` behind a "is it already so" guard, so the effect never answers its own write.
  effect(() => {
    // Par money is pinned rather than merely hidden, and over a touched field at that: a rate typed
    // against a dollar note would otherwise survive the switch back to lira, on a field that is no
    // longer on screen to correct.
    //
    // Reading the value is what makes this a standing invariant rather than a one-shot: it re-arms
    // the effect against a re-seed, which is how a dialog opening on the tenant's own currency used to
    // land at 0,00 with nothing to press. See `UnitPriceField.value`.
    if (pricedAtPar()) {
      if (unitPrice.value() !== 1) untracked(() => unitPrice.set(1));
      return;
    }

    // What a field nobody has typed in reads: the answer to the question on screen. Null is an empty
    // field, and there are two ways to it. Nobody quotes this valuable: that is an answer, and
    // writing it is the point — a zero here is a çeyrek handed out for nothing. Or the question
    // on screen has no answer yet, and the figure left by the one before it is not this line's: see
    // `quoted`.
    const suggested = quoted()?.unitPrice ?? null;

    // A price the seller typed is theirs, whatever the quote says or stops saying.
    //
    // Read here, tracked, and not inside `untracked` below: a field can stop counting as argued
    // without anybody having typed in it. Both dialogs call the box argued while it means the whole
    // line, so "Toplam" pressed over an empty quantity — nothing to convert, nothing typed — holds
    // the field through whatever the question does meanwhile, and "Birim fiyat" pressed again lets
    // it go. Untracked, that release never ran this, and the box kept the figure of an answer the
    // dialog had since left: a yarım saved at the çeyrek's price, under the yarım's own label.
    const argued = unitPrice.dirty();

    untracked(() => {
      if (argued || unitPrice.value() === suggested) return;
      unitPrice.set(suggested);
    });
  });

  // The four reasons there is no answer on screen are decided here, once, and are never two at a
  // time: a price is on its way, the lock has run out, the price could not be read — its ask
  // failed, or its lock would not open — or, none of those, nothing quotes this.
  //
  // A lock on its way comes first. The holder keeps a lapsed lock until its replacement is here, so
  // "lapsed" and "opening" are true together for the length of an open, and that is a wait: the
  // price will be asked on the new lock the moment it lands.
  const lapsed = computed(() => params.lock().expired() && !params.lock().opening());

  // A price is wanted and the lock to ask it on is still on its way.
  const awaitingLock = computed(
    () => wanted() !== undefined && params.lock().id() === null && params.lock().opening(),
  );

  return {
    rate: computed(() => quoted()?.rateUsed ?? null),
    // "Nothing to show yet, and something coming": the question's one ask is out, or the lock it
    // will be asked on is. Not a retry of an ask that failed: that one goes on saying it failed
    // until it lands.
    //
    // The wait for the lock counts, because without it the dialog read "Kur yok — fiyatı elle girin"
    // for the length of the open — on an empty basket, every time, since opening the dialog is what
    // takes the lock. That sentence is an instruction, and a seller who obeyed it had typed in the
    // field, so the lock's own price never filled it.
    isQuoting: computed(() => !lapsed() && !failed() && (quote.isLoading() || awaitingLock())),
    isLapsed: lapsed,
    failed,
    // What failed is what is asked again. With no lock there is no question to reload: the lock
    // is asked for, as it is when the selection first wants a price, and its landing asks the
    // question.
    retry: () => {
      if (lockFailed()) params.lock().need();
      else quote.reload();
    },
    pricedAtPar,
    // Par money is worth its face: the request is skipped entirely for it, so there is no answer
    // and the standard is 1 per unit rather than "unknown".
    standardUnitPrice: computed(() => (pricedAtPar() ? 1 : (quoted()?.unitPrice ?? null))),
    labelOnSave: (edited) => {
      if (pricedAtPar()) return null;

      const answer = quoted();
      if (answer !== null) return answer.unitPrice;

      // Nothing has answered: the quote is still out, or there is no lock to ask it on.
      if (!edited?.valuable) return null;

      // The form keeps every discriminator the seller last touched; the row names only the one its
      // kind needs. Narrowed the same way before the two are compared.
      const valuable = asset();

      return isSameValuable(edited.valuable, valuableRefOf(valuable.kind, valuable))
        ? edited.labelPrice
        : null;
    },
  };
}
