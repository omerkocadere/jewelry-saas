import { computed, inject, linkedSignal, type ResourceStatus, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  BoardPriceDto,
  DisplayCurrency,
  GetPriceBoardParams,
  ValuationSide,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { suppressErrors } from '@core/interceptors';
import { reloadWhile } from '@core/utils/reload-while';
import { valueOr } from '@core/utils/resource-value';
import { reportingRefusal } from '@shared/pricing/rate-lock';
import {
  isPricedAtPar,
  isSameValuable,
  type ValuablePrices,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { map } from 'rxjs/operators';
import { QUOTE_REFRESH_MS } from './valuable-quote';

/**
 * How old an answer may be and still price a tap while its refresh is in flight. Two refresh periods
 * — the board keeps the single quote's cadence ({@link QUOTE_REFRESH_MS}), for its reason: a tile left
 * on screen must not sell at the price it opened on. The steady refresh of an open tray never trips
 * it, and a tray reopened after a long while always does.
 */
const STALE_AFTER_MS = 2 * QUOTE_REFRESH_MS;

/**
 * Reads a board answer as prices.
 *
 * <p><b>Par money answers 1 without asking.</b> A lira against a lira has no rate, so the commonest
 * line on the counter does not wait for a request to be told so — and cannot be refused by one that
 * failed.</p>
 *
 * <p><b>Null is "nothing quotes this", and it is never turned into zero</b>: the caller opens the line
 * for the seller to price instead of adding it at nothing.</p>
 */
export function boardPrices(
  rows: readonly BoardPriceDto[],
  quoteIn: DisplayCurrency,
): ValuablePrices {
  return {
    priceOf: (ref) => {
      if (isPricedAtPar(ref.kind, ref.currency, quoteIn)) return 1;

      return rows.find((row) => isSameValuable(row.valuable, ref))?.unitPrice ?? null;
    },
  };
}

/**
 * Whether the answer on hand may price a tap.
 *
 * <p>Not while there is none. And not while a refresh is in flight over one older than
 * {@link STALE_AFTER_MS}: a refresh keeps the previous answer on screen, and a tray opened hours after
 * the counter loaded would otherwise add its first taps at the morning's price in the second before
 * the new one lands. In that second a tap asks for a price instead, and the dialog fetches its own.</p>
 */
export function boardUsable(answeredAt: number | null, refreshing: boolean, now: number): boolean {
  if (answeredAt === null) return false;

  return !refreshing || now - answeredAt <= STALE_AFTER_MS;
}

export interface PriceBoardParams {
  /** Which way the metal moves: the shop sells what it gives and buys what it takes. */
  readonly side: Signal<ValuationSide>;
  readonly quoteIn: Signal<DisplayCurrency>;
  /** True while a tray showing these prices is open — the only time the board is kept fresh. */
  readonly active: Signal<boolean>;
  /**
   * The basket's live rate lock, or null while it has none to price on. The board is asked on it,
   * and not asked at all without one — see {@link injectPriceBoard}.
   */
  readonly rateLockId: Signal<string | null>;
  /** Told when the server no longer knows the lock the board was asked on. */
  readonly lockRefused: (rateLockId: string) => void;
}

export interface PriceBoard extends ValuablePrices {
  /** Whether the prices may be used for a tap — see {@link boardUsable}. */
  readonly usable: Signal<boolean>;
  /**
   * The last answer was a failure — the tray says so, and offers {@link retry}. It stays said while a
   * retry or a refresh is on its way, and clears only when one lands.
   */
  readonly failed: Signal<boolean>;
  /** Asks the board again now, rather than at the next refresh. */
  retry(): void;
}

/** One board answer, and when it arrived. */
interface BoardAnswer {
  readonly rows: readonly BoardPriceDto[];
  readonly answeredAt: number;
}

/**
 * One side of the counter's price board, asked on the basket's rate lock and kept while a tray is
 * open.
 *
 * <p><b>Asked on the lock, and not at all without one.</b> A tile's price goes into the basket on a
 * tap, with nobody looking at it again — so it has to come off the same snapshot the fiş will be
 * sealed on. The board loads as the basket's lock opens, which is when a tray opens on an empty
 * basket or the first piece is scanned, and loads again when the basket takes a new lock. While the
 * basket has no live lock — one on its way, or one that has lapsed — there is no answer here, every
 * tile reads no price, and a tap opens the line's dialog instead of adding at a figure from another
 * snapshot.</p>
 *
 * <p><b>Re-asked as a tray opens on an answer older than a refresh</b>, and every fifteen seconds
 * while it stays open, by `reload` rather than a new request, so the figures on the tiles never blink
 * out while they are re-confirmed. On a lock the answer cannot change; what the refresh still does is
 * notice a lock the server has given up. A closed tray re-asks nothing, and neither does a lapsed
 * lock: `reload` over a board with nothing to ask is a no-op.</p>
 *
 * <p><b>A failure is the tray's to say, not a toast's.</b> The tray shows it in place with its retry
 * ({@link PriceBoard.failed}), so the request claims its own errors — and it has to: a feed that stays
 * down would otherwise raise a fresh toast every fifteen seconds for as long as the tray is open.</p>
 *
 * <p>Call from an injection context.</p>
 */
export function injectPriceBoard(params: PriceBoardParams): PriceBoard {
  const valuations = inject(ValuationsService);

  const board = rxResource({
    params: (): GetPriceBoardParams | undefined => {
      const rateLockId = params.rateLockId();

      return rateLockId === null
        ? undefined
        : { Side: params.side(), QuoteIn: params.quoteIn(), RateLockId: rateLockId };
    },
    stream: ({ params: query }) =>
      valuations.getPriceBoard(query, suppressErrors()).pipe(
        reportingRefusal<BoardPriceDto[]>(params.lockRefused, query.RateLockId),
        map((rows): BoardAnswer => ({ rows, answeredAt: Date.now() })),
      ),
  });

  // A failed board reads as no answer — every tap opening the dialog — rather than throwing from
  // `value()` inside change detection and taking the counter down with a basket on it.
  const answer = valueOr<BoardAnswer, null>(board, null);

  const prices = computed(() => boardPrices(answer()?.rows ?? [], params.quoteIn()));

  // A linked signal for the one thing the status alone cannot say: what the last *finished* ask
  // came to. A refresh in flight is neither failed nor fine, so it keeps the verdict it found —
  // read off the status, the notice blinked out for every fifteen-second retry of a feed still down.
  const failed = linkedSignal<ResourceStatus, boolean>({
    source: board.status,
    computation: (status, previous) =>
      status === 'loading' || status === 'reloading'
        ? (previous?.value ?? false)
        : status === 'error',
  });

  // The tray opening is itself a reason to re-ask — the board on screen may have been loaded minutes
  // ago, when the counter first opened — but only when that is so: a tray closed and reopened on an
  // answer seconds old keeps it. No answer at all is re-asked, which retries a failed board; over the
  // first load, still in flight, `reload` does nothing.
  reloadWhile(params.active, board, QUOTE_REFRESH_MS, {
    immediate: () => {
      const answeredAt = answer()?.answeredAt;

      return answeredAt === undefined || Date.now() - answeredAt > QUOTE_REFRESH_MS;
    },
  });

  return {
    priceOf: (ref: ValuableRef) => prices().priceOf(ref),
    // Re-read exactly when it can change: an answer landing, or a refresh starting. The clock is read
    // at those moments, which is the only time the age of the answer matters.
    usable: computed(() =>
      boardUsable(answer()?.answeredAt ?? null, board.isLoading(), Date.now()),
    ),
    failed: failed.asReadonly(),
    retry: () => board.reload(),
  };
}
