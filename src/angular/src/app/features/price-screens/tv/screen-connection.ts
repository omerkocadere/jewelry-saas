import { HttpStatusCode } from '@angular/common/http';
import { computed, inject, Injectable } from '@angular/core';
import type { PriceScreenDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { suppressErrors } from '@core/interceptors';
import { type AfterRefusal, BoardLine } from '../board-line';

/** What a TV shows: nothing yet, its pairing code, a paused notice, or its board. */
export type ScreenState =
  | { readonly kind: 'loading' }
  | { readonly kind: 'pairing' }
  | { readonly kind: 'inactive' }
  | { readonly kind: 'live'; readonly board: PriceScreenDto };

/** A paused shop is not going to un-pause in seconds; asking every five minutes is plenty. */
const PAUSED_RETRY_MS = 5 * 60_000;

/**
 * A TV's line to its board: a {@link BoardLine} under the screen's own cookie, and what each refusal
 * means on a shop window.
 *
 * <p><b>The answer decides the screen.</b> 401 (no screen cookie) and 404 (screen removed, cookie
 * cleared) both mean "show the pairing code"; 403 is a paused shop; anything else — the network, a
 * restarting server — keeps whatever is on screen and tries again, never back to pairing.</p>
 */
@Injectable()
export class ScreenConnection {
  private readonly api = inject(PriceScreensService);

  private readonly line = new BoardLine({
    // 'all': the TV shows its own states; no dialog or toast belongs on a shop window.
    read: () => this.api.getPriceScreen(suppressErrors('all')),
    streamPath: '/api/PriceScreens/screen/stream',
    afterRefusal: (status): AfterRefusal => {
      if (status === HttpStatusCode.Unauthorized || status === HttpStatusCode.NotFound)
        return 'stop';
      if (status === HttpStatusCode.Forbidden) return { retryIn: PAUSED_RETRY_MS };
      return 'backoff';
    },
  });

  readonly state = computed<ScreenState>(() => {
    const refusal = this.line.refusal();
    if (refusal === HttpStatusCode.Unauthorized || refusal === HttpStatusCode.NotFound)
      return { kind: 'pairing' };
    if (refusal === HttpStatusCode.Forbidden) return { kind: 'inactive' };

    const board = this.line.board();
    return board ? { kind: 'live', board } : { kind: 'loading' };
  });

  readonly moves = this.line.moves;
  readonly now = this.line.now;
  readonly stale = this.line.stale;
  readonly clock = this.line.clock;

  /** Reads the board, and on success listens for every board after it. */
  start(): void {
    this.line.start();
  }
}
