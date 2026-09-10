import { computed, effect, inject, untracked, type Signal } from '@angular/core';
import { rxResource, takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import type { DisplayCurrency, Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { valueOr } from '@core/utils/resource-value';
import { toKaratQueryValue } from '@shared/utils/product-helpers';
import {
  isPricedAtPar,
  isSameValuable,
  needsCoin,
  needsCurrency,
} from './valuable';
import { EMPTY, interval } from 'rxjs';
import { switchMap } from 'rxjs/operators';

/**
 * How often the quote refetches while a dialog sits open on the same selection.
 *
 * A seller who leaves a dialog open mid-conversation and only then presses "ekle" would otherwise
 * submit whatever price loaded when it first opened — gold moves in ten minutes, and nothing else
 * re-asks. The backend's own snapshot cache is 5 s (`SnapshotCacheTtlSeconds`), so this adds no real
 * DB load; it just keeps what is on screen from going stale.
 *
 * <p>It used to live in the sell dialog alone. The buy dialog, written from the same shape a week
 * later, never got it — so the shop's own price refreshed and the customer's did not. That is the
 * argument for this file existing at all.</p>
 */
const QUOTE_REFRESH_MS = 15_000;

/** What identifies the valuable being priced. Each one a signal: all of them move while a dialog is open. */
export interface ValuableQuoteParams {
  /** Whether the dialog is on screen. A closed one asks for nothing — the POS keeps both mounted. */
  readonly visible: Signal<boolean>;
  readonly kind: Signal<ValuableKind>;
  readonly currency: Signal<SettlementUnit>;
  readonly purity: Signal<Karat>;
  readonly goldCoinId: Signal<number | null>;
  /** Which way the metal is moving: the shop sells an item and buys a tender. */
  readonly side: 'Buy' | 'Sell';
  /** The currency the document is written in. */
  readonly quoteIn: Signal<DisplayCurrency>;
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
  /** No answer on screen yet — the first fetch of a selection, before anything can be shown. */
  readonly isQuoting: Signal<boolean>;
  /** An answer is on screen and is being re-asked. It stays put; this only says so. */
  readonly isRefreshing: Signal<boolean>;
  /** Money already in the document's own currency — no rate, so no price to show. */
  readonly pricedAtPar: Signal<boolean>;
  /**
   * What the whole line comes to at the shop's own rates — "bu hurdanın standart alış değeri
   * 10.374,00 ₺".
   *
   * <p>The server has always sent this beside the unit price and it was dropped on the floor. It is
   * the figure a seller negotiates against, and the one the gain on taking a hurda under the shop's
   * own milyem is measured from; without it on screen the seller is arguing from a per-gram price
   * and doing the multiplication in their head.</p>
   *
   * <p>Quoted for a quantity of 1, so a caller multiplies by its own. Asking per keystroke would
   * refetch on every digit of the weight.</p>
   */
  readonly standardUnitPrice: Signal<number | null>;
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

  const quote = rxResource({
    params: () => {
      if (!params.visible()) return undefined;

      // A lira against a lira is 1, every time. Asking the server was a round trip per open on the
      // commonest line there is, for an answer arithmetic already has.
      if (pricedAtPar()) return undefined;

      const { kind, currency, purity, goldCoinId } = asset();

      // A coin nobody has picked yet has no price. Returning undefined is what keeps the request from
      // going out at all — a null parameter is a valid value and would be sent.
      if (needsCoin(kind) && goldCoinId === null) return undefined;

      return {
        Kind: kind,
        Currency: needsCurrency(kind) ? currency : undefined,
        // Numeric on the query string: query binding goes through `Enum.TryParse`, not the JSON
        // converter, so it wants "22" where every response body says "22K" — see `Karat.cs`.
        Purity: needsCurrency(kind) || needsCoin(kind) ? undefined : toKaratQueryValue(purity),
        GoldCoinId: needsCoin(kind) ? (goldCoinId ?? undefined) : undefined,
        Quantity: 1,
        Side: params.side,
        QuoteIn: params.quoteIn(),
      };
    },
    stream: ({ params: query }) => valuations.valueValuable(query),
  });

  /**
   * The answer, or nothing — while it loads, and when the request failed.
   *
   * <p>Read through `valueOr` rather than `quote.value()?.…`: an errored resource <i>throws</i> from
   * `value()`, so the optional chain never runs. That mattered most in the `rate` computed below,
   * which the dialog binds: a valuation call failing — the rate feed down, a 500, a dropped
   * connection at the counter — threw during change detection and took the whole POS screen down
   * with a basket on it. Unquoted is a state this layer already handles everywhere else; an outage
   * has to land in it too, not on an error boundary.</p>
   *
   * <p>Failed and loading both read as `null` here, and the effect below is written to survive that:
   * `null?.unitPrice` is `undefined`, which is its "no answer yet" case, so a failed quote leaves
   * whatever the seller has typed alone instead of clearing it.</p>
   */
  const quoted = valueOr(quote, null);

  /*
   * Keeps the quote fresh while a dialog sits open on one selection.
   *
   * `reload`, not a new request. The tick used to be read inside `params`, so every fifteenth second
   * was a fresh request — status `loading`, which by contract carries no value. Everything derived
   * from the quote blinked out and back on a form somebody was reading: the standard price under the
   * box and the gain beside it, once a quarter-minute, over an answer that had not changed.
   * `reloading` holds the previous value while the next one is fetched, so nothing on screen moves
   * unless the number itself does.
   *
   * A subscription rather than an effect over a signal, because a timer is an event and not state.
   * Routed through `toSignal` it needed three workarounds for that mismatch: a running count to
   * survive signal equality (`interval` emits 0 first, which against an initial 0 is no change at
   * all, so the first refresh landed on the thirtieth second), an `effect` reading a value only to
   * discard it, and `untracked` around the reload so the effect did not subscribe to whatever the
   * resource touches. The stream simply calls the method.
   *
   * `switchMap` tears the interval down when `visible` flips false rather than leaving it running
   * for the lifetime of the POS screen, which keeps both dialogs mounted between opens.
   */
  toObservable(params.visible)
    .pipe(
      switchMap((open) => (open ? interval(QUOTE_REFRESH_MS) : EMPTY)),
      takeUntilDestroyed(),
    )
    .subscribe(() => quote.reload());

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

    const suggested = quoted()?.unitPrice;

    // undefined is "no answer yet". null is an answer — nobody quotes this — and writing it leaves
    // the field empty, which is the point: a zero here is a çeyrek out of the shop for nothing.
    if (suggested === undefined) return;

    untracked(() => {
      if (unitPrice.dirty()) return;
      unitPrice.set(suggested);
    });
  });

  return {
    rate: computed(() => quoted()?.rateUsed ?? null),
    // "Nothing to show yet" — deliberately not "the loader is running". `isLoading` covers
    // `reloading` too, so binding it directly would put the fifteen-second refresh back on screen as
    // "Kur alınıyor…" over a rate that is already there and about to be re-confirmed: the same
    // blink, moved one line up.
    isQuoting: computed(() => quote.isLoading() && !quote.hasValue()),
    // A refresh in flight over an answer already on screen. The rate stays where it is and this
    // rides beside it, so a seller can see the figure being re-asked without it going anywhere —
    // and can tell a live number from one nobody has managed to refresh.
    isRefreshing: computed(() => quote.isLoading() && quote.hasValue()),
    pricedAtPar,
    // Par money is worth its face: the request is skipped entirely for it, so `quoted` is null and
    // the standard is 1 per unit rather than "unknown".
    standardUnitPrice: computed(() => (pricedAtPar() ? 1 : (quoted()?.unitPrice ?? null))),
  };
}
