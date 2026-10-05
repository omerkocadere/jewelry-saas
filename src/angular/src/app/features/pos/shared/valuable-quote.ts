import { computed, effect, inject, linkedSignal, untracked, type Signal } from '@angular/core';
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
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import {
  isPricedAtPar,
  isSameValuable,
  needsCoin,
  needsCurrency,
  valuableRefOf,
  type ValuableRef,
} from '@shared/valuables/valuable';

/**
 * How often a price on screen is asked again while it stays open — a line dialog's quote, and a
 * counter tray's board.
 *
 * A seller who leaves a dialog open mid-conversation and only then presses "ekle" would otherwise
 * submit whatever price loaded when it first opened — gold moves in ten minutes, and nothing else
 * re-asks. The backend's own snapshot cache is 5 s (`SnapshotCacheTtlSeconds`), so this adds no real
 * DB load; it just keeps what is on screen from going stale.
 *
 * <p>It used to live in the sell dialog alone. The buy dialog, written from the same shape a week
 * later, never got it — so the shop's own price refreshed and the customer's did not. That is the
 * argument for this file existing at all, and for the board keeping this cadence rather than its
 * own.</p>
 */
export const QUOTE_REFRESH_MS = 15_000;

/** What identifies the valuable being priced. Each one a signal: all of them move while a dialog is open. */
export interface ValuableQuoteParams {
  /** Whether the dialog is on screen. A closed one asks for nothing — the POS keeps both mounted. */
  readonly visible: Signal<boolean>;
  readonly kind: Signal<ValuableKind>;
  readonly currency: Signal<SettlementUnit>;
  readonly purity: Signal<Karat>;
  readonly goldCoinId: Signal<number | null>;
  /** Which way the metal is moving: the shop sells an item and buys a tender. */
  readonly side: ValuationSide;
  /** The currency the document is written in. */
  readonly quoteIn: Signal<DisplayCurrency>;

  /**
   * The basket's live rate lock, or null while it has none to price on — none opened yet, one on
   * its way, or one that has lapsed.
   *
   * <p><b>No lock, no quote.</b> A price read off the market of this moment would go into a basket
   * that is sealed on another snapshot, which is the mismatch the lock exists to end. The dialog
   * waits; the seller can still type a price.</p>
   */
  readonly rateLockId: Signal<string | null>;

  /**
   * Whether the basket's lock is on its way — `RateLockHolder.opening`.
   *
   * <p>What tells a wait from an outage while {@link rateLockId} is null. With an open in flight the
   * price is coming, and the dialog says it is being fetched — see {@link ValuableQuote.isQuoting}.
   * With none, nothing is coming.</p>
   */
  readonly lockOpening: Signal<boolean>;

  /**
   * Whether the lock the basket holds has run out — `RateLockHolder.expired`.
   *
   * <p>The other reason {@link rateLockId} is null, and not an outage either: there was a rate and
   * its time is up. The dialog says that rather than asking for a price typed by hand — see
   * {@link ValuableQuote.isLapsed}.</p>
   *
   * <p><b>The lock's own state, not the basket's.</b> `SaleDraft.rateStale` is false on an empty
   * basket whatever its lock says, so a dialog left open on one through the lapse would be told
   * there was no rate. What the dialog is priced on is the lock.</p>
   */
  readonly lockExpired: Signal<boolean>;

  /**
   * Told that a price is wanted and the basket has no live lock to ask it on, with none on its
   * way — the till's way of asking for one.
   *
   * <p><b>Why the quote asks.</b> A dialog takes the lock as it opens only when what it opens on
   * needs a price (`opensOnAQuote`); one opened on the fiş's own money takes none. Turned to
   * dollars afterwards, its quote would wait on a lock nobody had asked for. Only this file knows
   * the moment a price starts being wanted, so it is said from here — once per thing wanted, see
   * {@link injectValuableQuote}.</p>
   *
   * <p><b>Which lock, and whether one may be taken at all, is the basket's to say</b>
   * (`SaleDraft.lockForPricing`): an empty basket takes a new one, and a basket whose own has
   * lapsed under its lines takes none until the rate is renewed. That is why this is told over a
   * lapsed lock too — the quote cannot tell those two baskets apart.</p>
   */
  readonly lockNeeded: () => void;

  /** Told when the server no longer knows the lock a quote was asked on. */
  readonly lockRefused: (rateLockId: string) => void;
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
   * fired once, at construction, and never again: opening the cash dialog on the shop's own currency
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
   * No answer on screen yet, and one is on its way — the first fetch of a selection, or the wait
   * for the basket's lock before that fetch can go out. To the seller they are one wait.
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
  /** An answer is on screen and is being re-asked. It stays put; this only says so. */
  readonly isRefreshing: Signal<boolean>;
  /** Money already in the document's own currency — no rate, so no price to show. */
  readonly pricedAtPar: Signal<boolean>;
  /**
   * What the whole line comes to at the shop's own rates — "bu hurdanın standart alış değeri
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
   * The label a line saved now leaves the dialog with: what the shop itself asks, or pays, for one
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
 * have one shop price in its dialog and another when the rate was renewed.</p>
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

/**
 * Prices a valuable while a dialog is open, and keeps the price fresh and honest.
 *
 * <p>Everything the two POS dialogs used to hold twice: the request that identifies the valuable, the
 * 15-second refresh, the par-money rule, and the effect that fills the price without ever
 * overwriting a negotiated one. What actually differs between the two — which side of the trade,
 * what the line becomes — stays in the dialogs.</p>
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
  // `ValuableQuoteParams.lockNeeded`.
  //
  // Told once per thing wanted: as the dialog opens on it, and as the selection turns to it. Only
  // `wanted` is tracked, and that is the point. Nothing is said again because the lock's own state
  // moved — an open that failed has been reported, and asking again as `lockOpening` fell back
  // would be a request loop against a server already refusing — and nothing is said by a clock: a
  // lock running out changes nothing that is wanted.
  //
  // A dialog that quotes as it opens has had its lock asked for by the till — a new one, on an
  // empty basket. That one is on its way by the time this runs, and nothing is said.
  effect(() => {
    if (wanted() === undefined) return;

    untracked(() => {
      if (params.rateLockId() === null && !params.lockOpening()) params.lockNeeded();
    });
  });

  // The question on screen, or undefined while nothing is asked. A computed of its own rather than
  // the resource's inline `params`, so the question has an identity `answered` below can compare:
  // the same object until something it reads changes, and another one the moment anything does.
  const question = computed((): ValueValuableParams | undefined => {
    const valuable = wanted();
    if (valuable === undefined) return undefined;

    // No live lock, no quote — see `ValuableQuoteParams.rateLockId`.
    const rateLockId = params.rateLockId();
    if (rateLockId === null) return undefined;

    return valuableQuery(valuable, params.side, params.quoteIn(), rateLockId);
  });

  const quote = rxResource({
    params: question,
    stream: ({ params: query }) =>
      valuations
        .valueValuable(query)
        .pipe(reportingRefusal<ValuationDto>(params.lockRefused, query.RateLockId)),
  });

  /**
   * The answer, or nothing — while it loads, and when the request failed.
   *
   * <p>Read through `valueOr` rather than `quote.value()?.…`: an errored resource <i>throws</i> from
   * `value()`, so the optional chain never runs. That mattered most for the `rate` the dialog
   * binds: a valuation call failing — the rate feed down, a 500, a dropped connection at the
   * counter — threw during change detection and took the whole POS screen down with a basket on
   * it. Unquoted is a state this layer already handles everywhere else; an outage has to land in
   * it too, not on an error boundary.</p>
   *
   * <p>Failed and loading both read as `null` here. What the dialog makes of that is
   * {@link answered}'s to say.</p>
   */
  const quoted = valueOr(quote, null);

  /**
   * The answer to the question on screen, or null while that question has none.
   *
   * <p><b>The one answer everything else reads.</b> The price field is filled from it, the rate and
   * the standard price beside the field are drawn from it, and the label a line is saved with is
   * taken from it — so the figure in the box and the label it leaves with can never be two
   * different readings. The difference from {@link quoted} is in the two ways an answer can go
   * missing.</p>
   *
   * <p><b>The question changed: the answer goes with it.</b> Another valuable, or another rate lock
   * — the basket's lapsed, or it took a new one. The figure on hand answered a question nobody is
   * asking any more, and left in the field it would be saved: a yarım at the çeyrek's price, or a
   * price read on one lock in a basket sealed on another. Compared here rather than read off the
   * resource's status, because an effect is not promised a look at every state in between.</p>
   *
   * <p><b>The same question was asked again and the ask failed: the answer stays.</b> The
   * fifteen-second refresh over a dropped connection. On a rate lock every answer to one question
   * is the same figure, so the one on hand is still true, and emptying the field would take a good
   * price off a form somebody is about to save.</p>
   */
  const answered = linkedSignal<
    { question: ValueValuableParams | undefined; answer: ValuationDto | null },
    ValuationDto | null
  >({
    source: () => ({ question: question(), answer: quoted() }),
    computation: ({ question: asked, answer }, previous) =>
      answer ??
      (previous !== undefined && previous.source.question === asked ? previous.value : null),
  });

  /*
   * Keeps the quote fresh while a dialog sits open on one selection — and only then: the POS keeps
   * both dialogs mounted between opens.
   *
   * `reload`, not a new request. The tick used to be read inside `params`, so every fifteenth second
   * was a fresh request — status `loading`, which by contract carries no value. Everything derived
   * from the quote blinked out and back on a form somebody was reading: the standard price under the
   * box and the gain beside it, once a quarter-minute, over an answer that had not changed.
   * `reloading` holds the previous value while the next one is fetched, so nothing on screen moves
   * unless the number itself does.
   *
   * On a rate lock the number cannot move — every answer comes off one snapshot. What the refresh
   * still does is notice a lock the server has given up while the dialog sat open, and say so.
   */
  reloadWhile(params.visible, quote, QUOTE_REFRESH_MS);

  effect(() => {
    // Par money is pinned rather than merely hidden, and over a touched field at that: a rate typed
    // against a dollar note would otherwise survive the switch back to lira, on a field that is no
    // longer on screen to correct.
    //
    // Reading the value is what makes this a standing invariant rather than a one-shot: it re-arms
    // the effect against a re-seed, which is how a dialog opening on the shop's own currency used to
    // land at 0,00 with nothing to press. See `UnitPriceField.value`.
    if (pricedAtPar()) {
      if (unitPrice.value() !== 1) untracked(() => unitPrice.set(1));
      return;
    }

    // What a field nobody has typed in reads: the answer to the question on screen. Null is an empty
    // field, and there are two ways to it. Nobody quotes this valuable: that is an answer, and
    // writing it is the point — a zero here is a çeyrek out of the shop for nothing. Or the question
    // on screen has no answer yet, and the figure left by the one before it is not this line's: see
    // `answered`.
    const suggested = answered()?.unitPrice ?? null;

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

  // The three reasons there is no answer on screen are decided here, once, and are never two at a
  // time: a price is on its way, the lock has run out, or — neither — nothing quotes this.
  //
  // A lock on its way comes first. The holder keeps a lapsed lock until its replacement is here, so
  // "lapsed" and "opening" are true together for the length of an open, and that is a wait: the
  // price will be asked on the new lock the moment it lands.
  const lapsed = computed(() => params.lockExpired() && !params.lockOpening());

  // A price is wanted and the lock to ask it on is still on its way.
  const awaitingLock = computed(
    () => wanted() !== undefined && params.rateLockId() === null && params.lockOpening(),
  );

  return {
    rate: computed(() => answered()?.rateUsed ?? null),
    // "Nothing to show yet, and something coming" — deliberately not "the loader is running".
    // `isLoading` covers `reloading` too, so binding it directly would put the fifteen-second
    // refresh back on screen as "Kur alınıyor…" over a rate that is already there and about to be
    // re-confirmed: the same blink, moved one line up.
    //
    // The wait for the lock counts, because without it the dialog read "Kur yok — fiyatı elle girin"
    // for the length of the open — on an empty basket, every time, since opening the dialog is what
    // takes the lock. That sentence is an instruction, and a seller who obeyed it had typed in the
    // field, so the lock's own price never filled it.
    isQuoting: computed(
      () => !lapsed() && answered() === null && (quote.isLoading() || awaitingLock()),
    ),
    isLapsed: lapsed,
    // A refresh in flight over an answer already on screen. The rate stays where it is and this
    // rides beside it, so a seller can see the figure being re-asked without it going anywhere —
    // and can tell a live number from one nobody has managed to refresh. Asked of `answered`, so
    // the retry after a refresh that failed rides beside the rate too, rather than replacing it.
    isRefreshing: computed(() => answered() !== null && quote.isLoading()),
    pricedAtPar,
    // Par money is worth its face: the request is skipped entirely for it, so there is no answer
    // and the standard is 1 per unit rather than "unknown".
    standardUnitPrice: computed(() => (pricedAtPar() ? 1 : (answered()?.unitPrice ?? null))),
    labelOnSave: (edited) => {
      if (pricedAtPar()) return null;

      const answer = answered();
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
