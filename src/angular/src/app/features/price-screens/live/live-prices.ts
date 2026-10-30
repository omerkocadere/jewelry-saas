import { DATE_PIPE_DEFAULT_OPTIONS, DatePipe, DOCUMENT } from '@angular/common';
import { HttpStatusCode } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  type ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { BoardFigure } from '../board-figure';
import { BoardLine } from '../board-line';
import { boardView } from '../board-view';
import { idleCursor } from '../idle-cursor';
import { keepScreenAwake } from '../keep-awake';
import { TV_DATE_OPTIONS } from '../turkey-time';
import { TvBoard } from '../tv-board';

/**
 * `/live-prices` — the tenant's buy and sell prices for its own people, live, with no TV and no pairing.
 *
 * <p><b>The TV's board, in the app.</b> The same prices as every TV of the tenant, over the same kind of
 * line ({@link BoardLine}), and by the same rule: when the line goes quiet the figures come down, since a
 * price read off a stale page is one the tenant may be held to. Every line the counter prices, because no
 * screen chose for it.</p>
 *
 * <p><b>Full screen is the TV board.</b> For the computer behind a tenant's TV, or a monitor turned to the
 * window: the page's own element goes full screen and draws the very board a paired TV draws, keeping the
 * screen awake while it does. Offered only where the browser can — an iPhone cannot put a page element
 * full screen.</p>
 *
 * <p>Times read in Turkey, as on a TV: the prices are the Turkish market's, whatever the device's zone.</p>
 */
@Component({
  selector: 'app-live-prices',
  imports: [BoardFigure, ButtonDirective, DatePipe, EmptyState, PageHeader, Skeleton, TvBoard],
  providers: [{ provide: DATE_PIPE_DEFAULT_OPTIONS, useValue: TV_DATE_OPTIONS }],
  templateUrl: './live-prices.html',
  host: { '(document:fullscreenchange)': 'onFullscreenChange()' },
})
export class LivePrices {
  private readonly api = inject(PriceScreensService);
  private readonly document = inject(DOCUMENT);
  protected readonly t = injectT();

  protected readonly line = new BoardLine({
    // The page shows its own states — loading, silent, refused — so no toast repeats them on each retry.
    read: () => this.api.getLivePrices(suppressErrors()),
    streamPath: '/api/PriceScreens/live/stream',
    // 403 is an account with no tenant, which no retry changes. A 401 never gets here: the app's
    // interceptor signs the person out, and leaving the page ends the line.
    afterRefusal: (status) => (status === HttpStatusCode.Forbidden ? 'stop' : 'backoff'),
  });

  protected readonly board = this.line.board;

  protected readonly unavailable = computed(
    () => this.line.refusal() === HttpStatusCode.Forbidden && this.board() === null,
  );

  protected readonly view = boardView(this.board, this.line.stale, this.line.clock);

  /** Checked once: whether this browser can put an element full screen at all. */
  protected readonly canFullscreen = this.document.fullscreenEnabled === true;

  protected readonly fullscreen = signal(false);

  /** Full screen is a TV's view, and hides a still pointer the way a TV does. */
  protected readonly cursor = idleCursor();

  private readonly stage = viewChild.required<ElementRef<HTMLElement>>('stage');
  private releaseWakeLock: (() => void) | null = null;

  constructor() {
    this.line.start();

    inject(DestroyRef).onDestroy(() => this.releaseWakeLock?.());
  }

  protected enterFullscreen(): void {
    // Refused (a browser policy, a frame): the list stays, which is all there is to fall back to.
    this.stage()
      .nativeElement.requestFullscreen()
      .catch(() => undefined);
  }

  /** Esc, the browser's own control, or this page's button — whichever way, the page follows. */
  protected onFullscreenChange(): void {
    const isStage = this.document.fullscreenElement === this.stage().nativeElement;
    this.fullscreen.set(isStage);

    if (isStage) this.releaseWakeLock ??= keepScreenAwake(this.document);
    else {
      this.releaseWakeLock?.();
      this.releaseWakeLock = null;
    }
  }
}
