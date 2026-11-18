import { HttpErrorResponse } from '@angular/common/http';
import { computed, DestroyRef, inject, InjectionToken, signal } from '@angular/core';
import type { PriceScreenDto } from '@core/api/models';
import { openSseStream, parseSseData, sseBackoff } from '@core/utils/sse.utils';
import { type Observable, type Subscription, take } from 'rxjs';
import { isStale, priceMoves, type RowMove } from './price-screen-rows';

/** Opens a board's SSE stream — a seam, so a spec can drive the stream by hand. */
export const OPEN_BOARD_STREAM = new InjectionToken<(path: string) => EventSource>(
  'OPEN_BOARD_STREAM',
  { factory: () => openSseStream },
);

/** How long a moved price stays lit. */
const MOVE_LIT_MS = 1_600;

/**
 * What a line does once a read is refused: back off and try again, try again after a set wait, or stop
 * — forgetting its board — until its owner starts it again.
 */
export type AfterRefusal = 'backoff' | 'stop' | { readonly retryIn: number };

export interface BoardLineOptions {
  /** One read of the board: how every connection starts, and what a closed stream falls back to. */
  readonly read: () => Observable<PriceScreenDto>;
  /** The SSE route that carries every board after the read. */
  readonly streamPath: string;
  /** Given the refused read's HTTP status (0 when nothing answered at all). */
  readonly afterRefusal: (status: number) => AfterRefusal;
}

/**
 * A live board's line to the server — a TV's or the app's: the first read, the stream after it, and
 * what the board should believe about both.
 *
 * <p><b>Silence is a state.</b> The server sends a board when one changes and a ping every 30 s, so a
 * minute of nothing means the line is cut: {@link stale} goes true and the board stops showing
 * figures, because a price that stays up after the market has moved is one the tenant may be held to.
 * The line then starts over rather than wait for the dead connection to report itself.</p>
 *
 * <p><b>The server's clock, not the device's.</b> Every board and ping carries the server's time; the
 * board's clock runs on the offset, since a TV's own clock is often minutes out.</p>
 *
 * <p><b>The owner decides what a refusal means.</b> A TV's 401 is its pairing code, a person's 403 an
 * account with no tenant; this only reports the status in {@link refusal} and does as
 * {@link BoardLineOptions.afterRefusal} says. A refusal it backs off from is no answer — the network, a
 * restarting server — so it leaves {@link refusal} as it was and raises {@link unanswered} instead: a
 * paused TV whose retry finds no network is still paused.</p>
 *
 * <p><b>One read at a time, and closed with its owner even mid-read.</b> Built in an injection context — a
 * field of the component or service that owns it — and ended with it. A read still on its way is cancelled
 * by the next {@link start} and by the owner going away: a superseded read that landed anyway would open a
 * second stream nothing tracks — or, refused late, flip a live board back to what it showed before — and a
 * read landing after the owner is gone would leave a stream running behind a page already left.</p>
 */
export class BoardLine {
  private readonly openStream = inject(OPEN_BOARD_STREAM);
  private readonly options: BoardLineOptions;

  private readonly current = signal<PriceScreenDto | null>(null);
  private readonly refused = signal<number | null>(null);
  private readonly noAnswer = signal(false);
  private readonly lit = signal<ReadonlyMap<string, RowMove>>(new Map());
  private readonly lastMessageAt = signal<number | null>(null);
  private readonly clockOffset = signal(0);

  /** The last board accepted, or null before the first — and after a refusal that stopped the line. */
  readonly board = this.current.asReadonly();

  /** The status of the last refusal the owner stops or waits on, until a board is accepted again. */
  readonly refusal = this.refused.asReadonly();

  /** The last read got no answer worth showing and is being retried, until a board is accepted again. */
  readonly unanswered = this.noAnswer.asReadonly();

  /** Which way each price moved on the last board — lit briefly, then cleared. */
  readonly moves = this.lit.asReadonly();

  /** A one-second tick: what the clock and the staleness read against. */
  readonly now = signal(Date.now());

  readonly stale = computed(() => isStale(this.lastMessageAt(), this.now()));

  /**
   * The server's time now, run forward from its last word — to the minute, since no board shows a
   * second: a new `Date` every tick would redraw the whole board every second for nothing.
   */
  readonly clock = computed(
    () => new Date(Math.floor((this.now() + this.clockOffset()) / 60_000) * 60_000),
    { equal: (a, b) => a.getTime() === b.getTime() },
  );

  private stream: EventSource | null = null;
  private reading?: Subscription;
  private retryTimer?: ReturnType<typeof setTimeout>;
  private movesTimer?: ReturnType<typeof setTimeout>;
  private readonly backoff = sseBackoff();
  private closed = false;

  constructor(options: BoardLineOptions) {
    this.options = options;

    const tick = setInterval(() => {
      this.now.set(Date.now());
      // A connection that dies without a word raises no error until TCP gives up, minutes later; an
      // open stream that has gone stale is the line's own cue to start over.
      if (this.stream && this.stale()) this.start();
    }, 1_000);

    inject(DestroyRef).onDestroy(() => {
      this.closed = true;
      clearInterval(tick);
      clearTimeout(this.retryTimer);
      clearTimeout(this.movesTimer);
      this.reading?.unsubscribe();
      this.closeStream();
    });
  }

  /**
   * Reads the board, and on success listens for every board after it — in place of whatever read or
   * stream the line had.
   */
  start(): void {
    if (this.closed) return;
    clearTimeout(this.retryTimer);
    this.reading?.unsubscribe();
    this.closeStream();

    this.reading = this.options
      .read()
      .pipe(take(1))
      .subscribe({
        next: (board) => {
          this.accept(board);
          this.listen();
        },
        error: (error: unknown) =>
          this.refuse(error instanceof HttpErrorResponse ? error.status : 0),
      });
  }

  private refuse(status: number): void {
    const next = this.options.afterRefusal(status);

    if (next === 'backoff') {
      this.noAnswer.set(true);
      this.retryLater();
      return;
    }

    this.refused.set(status);
    if (next === 'stop') {
      this.current.set(null);
    } else {
      this.retryTimer = setTimeout(() => this.start(), next.retryIn);
    }
  }

  private listen(): void {
    const stream = this.openStream(this.options.streamPath);
    this.stream = stream;

    // Only an open stream is the line being back — a read can succeed where a proxy kills the stream.
    stream.addEventListener('open', () => this.backoff.reset());

    stream.addEventListener('board', (event) => {
      const board = parseSseData<PriceScreenDto>(event);
      if (board) this.accept(board);
    });

    stream.addEventListener('ping', (event) => {
      this.lastMessageAt.set(Date.now());
      this.syncClock(event.data);
    });

    // The board's own answer changed — a TV's screen removed, its tenant paused: ask again, and let the
    // answer say which.
    stream.addEventListener('screen-closed', () => this.start());

    // The browser would retry on its own schedule; ours backs off, and re-reads first so a refusal is
    // noticed rather than retried forever.
    stream.addEventListener('error', () => {
      this.closeStream();
      this.retryLater();
    });
  }

  private accept(board: PriceScreenDto): void {
    this.lit.set(priceMoves(this.current()?.rows ?? null, board.rows));
    clearTimeout(this.movesTimer);
    this.movesTimer = setTimeout(() => this.lit.set(new Map()), MOVE_LIT_MS);

    this.lastMessageAt.set(Date.now());
    this.syncClock(board.serverTime);
    this.refused.set(null);
    this.noAnswer.set(false);
    this.current.set(board);
  }

  private syncClock(serverTime: string): void {
    const at = Date.parse(serverTime);
    if (!Number.isNaN(at)) this.clockOffset.set(at - Date.now());
  }

  private retryLater(): void {
    if (this.closed) return;
    clearTimeout(this.retryTimer);
    this.retryTimer = setTimeout(() => this.start(), this.backoff.next());
  }

  private closeStream(): void {
    this.stream?.close();
    this.stream = null;
  }
}
