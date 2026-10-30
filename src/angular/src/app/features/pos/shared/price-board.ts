import { computed, inject, linkedSignal, untracked, type Signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type {
  BoardPriceDto,
  DisplayCurrency,
  GetPriceBoardParams,
  ValuationSide,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { reportingRefusal, type RateLockHolder } from '@shared/pricing/rate-lock';
import {
  isPricedAtPar,
  isSameValuable,
  type ValuablePrices,
  type ValuableRef,
} from '@shared/valuables/valuable';
import { failedAsk } from './failed-ask';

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

/** What a tray would have its side of the board answer, as things stand. */
interface BoardWanted {
  readonly side: ValuationSide;
  readonly quoteIn: DisplayCurrency;
  /** The basket's live rate lock, or null while it has none. */
  readonly rateLockId: string | null;
  /** Whether a tray is open to show the answer. */
  readonly trayOpen: boolean;
}

/** What the board was asked the time before, and what came of it. */
interface BoardAsked {
  /** The question it had — what {@link boardQuestion} answered then. */
  readonly question: GetPriceBoardParams | undefined;
  /** Whether a tray was open then. */
  readonly trayOpen: boolean;
  /** Whether that question's ask failed, so that the board has no answer to it. */
  readonly failed: boolean;
}

/**
 * The question a board is asked, or undefined while it is asked nothing.
 *
 * <p><b>Asked when a tray is open and the basket has a live lock — never because the basket took
 * one.</b> A board used to be keyed on the lock alone, so both sides were read on every lock: a
 * piece scanned, a dialog opened, with no tile on screen to show a price. A request leaves when
 * something on screen needs a price it does not have.</p>
 *
 * <p><b>Once asked, it is that very question for as long as the lock is the basket's</b>, tray shut
 * or open again: the question it had is handed back as it is, the same object, and a question that
 * has not changed sends nothing. On a lock the answer cannot change, so the one on hand is still
 * true.</p>
 *
 * <p><b>Another lock is another question, and the old one goes whether or not a tray is open.</b>
 * So does the answer it was holding: kept through a shut tray, it would price the next tap at a
 * figure from a snapshot the fiş will not be sealed on.</p>
 *
 * <p><b>One question is asked twice in one case only: its ask failed, and a tray is opening over
 * it again.</b> A failed ask left no answer, and the seller coming back to the tray is the next
 * reason to want one. Not while the tray it failed under stays open — that is the tray's to show,
 * with its retry — and never on a clock.</p>
 *
 * @param last What the board was asked the time before, or undefined the first time.
 */
export function boardQuestion(
  wanted: BoardWanted,
  last: BoardAsked | undefined,
): GetPriceBoardParams | undefined {
  const { side, quoteIn, rateLockId, trayOpen } = wanted;

  if (rateLockId === null) return undefined;

  const asked = last?.question;
  const unchanged =
    asked?.RateLockId === rateLockId && asked.Side === side && asked.QuoteIn === quoteIn;
  const reopenedOverAFailure = last?.failed === true && trayOpen && !last.trayOpen;

  if (unchanged && !reopenedOverAFailure) return asked;

  return trayOpen ? { Side: side, QuoteIn: quoteIn, RateLockId: rateLockId } : undefined;
}

export interface PriceBoardParams {
  /** Which way the metal moves: the tenant sells what it gives and buys what it takes. */
  readonly side: Signal<ValuationSide>;
  readonly quoteIn: Signal<DisplayCurrency>;
  /**
   * True while a tray showing these prices is open, and on screen — the only time the board is
   * asked.
   */
  readonly active: Signal<boolean>;
  /** The basket's rate lock as the board is shown it — see {@link BoardLock}. */
  readonly lock: Signal<BoardLock>;
}

/**
 * The basket's rate lock as a tray's board is shown it — `SaleDraft.rateLock`, handed on as it is,
 * and no more of it than a board uses.
 *
 * <p><b>`liveId` — the basket's live rate lock, or null while it has none to price on.</b> The
 * board is asked on it, and not asked at all without one — see {@link boardQuestion}. Read off the
 * holder where it stands, so a tap is never priced on a lock the basket left a moment ago and a
 * pass has not yet said so.</p>
 *
 * <p><b>`refuse(id)` — told when the server no longer knows the lock the board was asked on.</b>
 * Said to the lock itself: it used to leave the tray as an output for the screen to carry to the
 * basket, once per tray.</p>
 */
export type BoardLock = Pick<RateLockHolder, 'liveId' | 'refuse'>;

export interface PriceBoard extends ValuablePrices {
  /**
   * Whether the prices may be used for a tap: the board has answered, on the lock the basket
   * holds. However long ago — on a lock the answer does not age.
   */
  readonly usable: Signal<boolean>;
  /**
   * The ask on the basket's lock failed — the tray says so, and offers {@link retry}. It stays said
   * while that retry is on its way, and clears only when one lands. It is about the ask that
   * failed: the first read on another lock has not.
   */
  readonly failed: Signal<boolean>;
  /** Asks the board again now — the seller's own tap on the failure the tray is showing. */
  retry(): void;
}

/**
 * One side of the counter's price board, asked on the basket's rate lock while a tray is open to
 * show it.
 *
 * <p><b>Asked on the lock, and not at all without one.</b> A tile's price goes into the basket on a
 * tap, with nobody looking at it again — so it has to come off the same snapshot the fiş will be
 * sealed on. While the basket has no live lock — one on its way, or one that has lapsed — there is
 * no answer here, every tile reads no price, and a tap opens the line's dialog instead of adding at
 * a figure from another snapshot.</p>
 *
 * <p><b>Asked while its tray is open, once per lock.</b> A tray opening for the first time on a
 * lock asks; shut and opened again on that lock it asks nothing, and neither does a lock the basket
 * takes while the tray is shut — a piece scanned, a dialog — until a tray opens on it. The rule is
 * {@link boardQuestion}'s.</p>
 *
 * <p><b>No clock asks it again.</b> It used to be re-asked every fifteen seconds while a tray stayed
 * open, and as a tray opened on an answer older than that. On a lock the answer cannot change, so
 * all a re-ask could find was a lock the server had given up early — and the next request that
 * carries the lock finds that anyway: a scan, a quote, the fiş. An answer on hand is never asked
 * for twice.</p>
 *
 * <p><b>A failure is the tray's to say, not a toast's.</b> The tray shows it in place with its retry
 * ({@link PriceBoard.failed}), so the request claims its own errors: said by the interceptor as
 * well, one failure would reach the seller twice.</p>
 *
 * <p><b>A board whose ask failed has no answer, and is asked again three ways</b>, each of them a
 * tap: the retry the tray offers, its tray next opening ({@link boardQuestion}), and the basket
 * taking another lock — which is another question.</p>
 *
 * <p>Call from an injection context.</p>
 */
export function injectPriceBoard(params: PriceBoardParams): PriceBoard {
  const valuations = inject(ValuationsService);

  // Which question's last finished ask failed — `failedAsk` says why it is written as an ask
  // finishes. Here there is one reason more: the question below is asked what came of the one
  // before it, and it cannot ask the resource that without going in a circle — the resource is
  // built from it.
  const asks = failedAsk<GetPriceBoardParams>();

  // A signal of its own rather than the resource's inline `params`, and a linked one: what is
  // asked now depends on what was asked before. Read inline, `active` would make every tray
  // closing a resource with nothing to ask — which drops its value — and every reopening a new
  // request for the answer just thrown away.
  const question = linkedSignal<BoardWanted, GetPriceBoardParams | undefined>({
    source: () => ({
      side: params.side(),
      quoteIn: params.quoteIn(),
      rateLockId: params.lock().liveId(),
      trayOpen: params.active(),
    }),
    computation: (wanted, previous) =>
      boardQuestion(
        wanted,
        previous && {
          question: previous.value,
          trayOpen: previous.source.trayOpen,
          // Untracked: a failure landing is no reason to ask anything.
          failed: untracked(() => asks.isOf(previous.value)),
        },
      ),
  });

  const board = rxResource({
    params: question,
    stream: ({ params: query }) =>
      valuations.getPriceBoard(query, suppressErrors()).pipe(
        reportingRefusal<BoardPriceDto[]>((id) => params.lock().refuse(id), query.RateLockId),
        asks.following(query),
      ),
  });

  // A failed board reads as no answer — every tap opening the dialog — rather than throwing from
  // `value()` inside change detection and taking the counter down with a basket on it.
  const rows = valueOr<BoardPriceDto[], null>(board, null);

  const prices = computed(() => boardPrices(rows() ?? [], params.quoteIn()));

  // A verdict is about one ask. The tray's own retry asks that very question again, so it goes on
  // reading as failed until the retry lands — the notice does not blink out for the length of it.
  // Another lock's question, or the same one asked anew as a tray opens again, has not failed.
  const failed = computed(() => asks.isOf(question()));

  return {
    priceOf: (ref: ValuableRef) => prices().priceOf(ref),
    usable: computed(() => rows() !== null),
    failed,
    retry: () => board.reload(),
  };
}
