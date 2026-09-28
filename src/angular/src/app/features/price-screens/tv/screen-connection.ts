import { HttpErrorResponse, HttpStatusCode } from '@angular/common/http';
import { computed, DestroyRef, inject, Injectable, InjectionToken, signal } from '@angular/core';
import type { PriceScreenDto, PriceScreenRowDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { suppressErrors } from '@core/interceptors';
import { openSseStream, parseSseData } from '@core/utils/sse.utils';
import { firstValueFrom } from 'rxjs';
import { isStale, priceMoves, type RowMove } from '../price-screen-rows';

/** What a TV shows: nothing yet, its pairing code, a paused notice, or its board. */
export type ScreenState =
  | { readonly kind: 'loading' }
  | { readonly kind: 'pairing' }
  | { readonly kind: 'inactive' }
  | { readonly kind: 'live'; readonly board: PriceScreenDto };

/** Opens the screen's SSE stream — a seam, so a spec can drive the stream by hand. */
export const OPEN_SCREEN_STREAM = new InjectionToken<(path: string) => EventSource>(
  'OPEN_SCREEN_STREAM',
  {
    factory: () => openSseStream,
  },
);

const STREAM_PATH = '/api/PriceScreens/screen/stream';
const FIRST_RETRY_MS = 5_000;
const MAX_RETRY_MS = 30_000;
/** A paused shop is not going to un-pause in seconds; asking every five minutes is plenty. */
const PAUSED_RETRY_MS = 5 * 60_000;
/** How long a moved price stays lit. */
const MOVE_LIT_MS = 1_600;

/**
 * A TV's line to its board: the first read, the live stream after it, and what the screen should
 * believe about both.
 *
 * <p><b>The answer decides the screen.</b> 401 (no screen cookie) and 404 (screen removed, cookie
 * cleared) both mean "show the pairing code"; 403 is a paused shop; anything else — the network, a
 * restarting server — keeps whatever is on screen and tries again, never back to pairing.</p>
 *
 * <p><b>Silence is a state.</b> The server sends a board when one changes and a ping every 30 s, so a
 * minute of nothing means the line is cut: {@link stale} goes true and the board stops showing
 * figures, because a price that stays up after the market has moved is one the shop may be held to.
 * The TV then starts over rather than wait for the dead connection to report itself.</p>
 *
 * <p><b>The server's clock, not the TV's.</b> Every board and ping carries the server's time; the
 * screen's clock runs on the offset, since a TV's own clock is often minutes out.</p>
 */
@Injectable()
export class ScreenConnection {
  private readonly api = inject(PriceScreensService);
  private readonly openStream = inject(OPEN_SCREEN_STREAM);

  readonly state = signal<ScreenState>({ kind: 'loading' });

  /** Which way each price moved on the last board — lit briefly, then cleared. */
  readonly moves = signal<ReadonlyMap<string, RowMove>>(new Map());

  /** A one-second tick: what the clock and the staleness read against. */
  readonly now = signal(Date.now());

  private readonly lastMessageAt = signal<number | null>(null);
  private readonly clockOffset = signal(0);

  readonly stale = computed(() => isStale(this.lastMessageAt(), this.now()));

  /** The server's time now, run forward from its last word. */
  readonly clock = computed(() => new Date(this.now() + this.clockOffset()));

  private stream: EventSource | null = null;
  private previousRows: readonly PriceScreenRowDto[] | null = null;
  private retryTimer?: ReturnType<typeof setTimeout>;
  private movesTimer?: ReturnType<typeof setTimeout>;
  private retryDelay = FIRST_RETRY_MS;

  constructor() {
    const tick = setInterval(() => {
      this.now.set(Date.now());
      // A connection that dies without a word raises no error until TCP gives up, minutes later; an
      // open stream that has gone stale is the TV's own cue to start over.
      if (this.stream && this.stale()) this.start();
    }, 1_000);

    inject(DestroyRef).onDestroy(() => {
      clearInterval(tick);
      clearTimeout(this.retryTimer);
      clearTimeout(this.movesTimer);
      this.closeStream();
    });
  }

  /** Reads the board, and on success listens for every board after it. */
  start(): void {
    clearTimeout(this.retryTimer);
    this.closeStream();
    void this.read();
  }

  private async read(): Promise<void> {
    try {
      // 'all': the TV shows its own states; no dialog or toast belongs on a shop window.
      const board = await firstValueFrom(this.api.getPriceScreen(suppressErrors('all')));
      this.accept(board);
      this.listen();
    } catch (error) {
      this.refused(error);
    }
  }

  private refused(error: unknown): void {
    const status = error instanceof HttpErrorResponse ? error.status : 0;

    if (status === HttpStatusCode.Unauthorized || status === HttpStatusCode.NotFound) {
      this.previousRows = null;
      this.state.set({ kind: 'pairing' });
      return;
    }

    if (status === HttpStatusCode.Forbidden) {
      this.state.set({ kind: 'inactive' });
      this.retryTimer = setTimeout(() => this.start(), PAUSED_RETRY_MS);
      return;
    }

    this.retryLater();
  }

  private listen(): void {
    const stream = this.openStream(STREAM_PATH);
    this.stream = stream;

    // Only an open stream is the line being back — a read can succeed where a proxy kills the stream.
    stream.addEventListener('open', () => (this.retryDelay = FIRST_RETRY_MS));

    stream.addEventListener('board', (event) => {
      const board = parseSseData<PriceScreenDto>(event);
      if (board) this.accept(board);
    });

    stream.addEventListener('ping', (event) => {
      this.lastMessageAt.set(Date.now());
      this.syncClock(event.data);
    });

    // Removed, or the shop paused: ask again, and let the answer say which.
    stream.addEventListener('screen-closed', () => this.start());

    // The browser would retry on its own schedule; ours backs off, and re-reads first so a removed
    // screen is noticed rather than retried forever.
    stream.addEventListener('error', () => {
      this.closeStream();
      this.retryLater();
    });
  }

  private accept(board: PriceScreenDto): void {
    this.moves.set(priceMoves(this.previousRows, board.rows));
    clearTimeout(this.movesTimer);
    this.movesTimer = setTimeout(() => this.moves.set(new Map()), MOVE_LIT_MS);

    this.previousRows = board.rows;
    this.lastMessageAt.set(Date.now());
    this.syncClock(board.serverTime);
    this.state.set({ kind: 'live', board });
  }

  private syncClock(serverTime: string): void {
    const at = Date.parse(serverTime);
    if (!Number.isNaN(at)) this.clockOffset.set(at - Date.now());
  }

  private retryLater(): void {
    clearTimeout(this.retryTimer);
    this.retryTimer = setTimeout(() => this.start(), this.retryDelay);
    this.retryDelay = Math.min(this.retryDelay * 2, MAX_RETRY_MS);
  }

  private closeStream(): void {
    this.stream?.close();
    this.stream = null;
  }
}
