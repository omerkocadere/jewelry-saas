import { DATE_PIPE_DEFAULT_OPTIONS, DatePipe, DOCUMENT } from '@angular/common';
import { HttpStatusCode } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  type ElementRef,
  inject,
  LOCALE_ID,
  signal,
  viewChild,
} from '@angular/core';
import type { PriceScreenRowDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { BoardLine } from '../board-line';
import { idleCursor } from '../idle-cursor';
import { keepScreenAwake } from '../keep-awake';
import {
  boardFigures,
  currencySymbol,
  GROUP_ACCENT,
  groupRows,
  isFeedSilent,
  rowLabel,
  sinceFormat,
  type ScreenGroup,
} from '../price-screen-rows';
import { TV_DATE_OPTIONS } from '../tv/turkey-time';
import { TvBoard } from '../tv/tv-board';

/**
 * `/live-prices` — the shop's buy and sell prices for its own people, live, with no TV and no pairing.
 *
 * <p><b>The TV's board, in the app.</b> The same prices as every TV of the shop, over the same kind of
 * line ({@link BoardLine}), and by the same rule: when the line goes quiet the figures come down, since a
 * price read off a stale page is one the shop may be held to. Every line the counter prices, because no
 * screen chose for it.</p>
 *
 * <p><b>Full screen is the TV board.</b> For the computer behind a shop's TV, or a monitor turned to the
 * window: the page's own element goes full screen and draws the very board a paired TV draws, keeping the
 * screen awake while it does. Offered only where the browser can — an iPhone cannot put a page element
 * full screen.</p>
 *
 * <p>Times read in Turkey, as on a TV: the prices are the Turkish market's, whatever the device's zone.</p>
 */
@Component({
  selector: 'app-live-prices',
  imports: [ButtonDirective, DatePipe, EmptyState, PageHeader, Skeleton, TvBoard],
  providers: [{ provide: DATE_PIPE_DEFAULT_OPTIONS, useValue: TV_DATE_OPTIONS }],
  templateUrl: './live-prices.html',
  styleUrl: './live-prices.css',
  host: { '(document:fullscreenchange)': 'onFullscreenChange()' },
})
export class LivePrices {
  private readonly api = inject(PriceScreensService);
  private readonly document = inject(DOCUMENT);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();

  protected readonly line = new BoardLine({
    // The page shows its own states — loading, silent, refused — so no toast repeats them on each retry.
    read: () => this.api.getLivePrices(suppressErrors()),
    streamPath: '/api/PriceScreens/live/stream',
    // 403 is an account with no shop, which no retry changes. A 401 never gets here: the app's
    // interceptor signs the person out, and leaving the page ends the line.
    afterRefusal: (status) => (status === HttpStatusCode.Forbidden ? 'stop' : 'backoff'),
  });

  protected readonly board = this.line.board;

  protected readonly unavailable = computed(
    () => this.line.refusal() === HttpStatusCode.Forbidden && this.board() === null,
  );

  protected readonly groups = computed(() => groupRows(this.board()?.rows ?? []));

  /** The line is cut, or the rate feed has gone quiet: no figure the market may have left behind. */
  protected readonly offline = computed(() => {
    const board = this.board();
    return this.line.stale() || (board !== null && isFeedSilent(board.rows));
  });

  protected readonly status = computed(() => {
    if (this.line.stale()) return this.t('priceScreen.offline');
    return this.offline() ? this.t('priceScreen.noFeed') : this.t('priceScreen.live');
  });

  protected readonly updatedAt = computed(() => {
    const asOf = this.board()?.pricesAsOf;
    return asOf ? new Date(asOf) : null;
  });

  /** "23:55" for earlier today, "Cuma 23:55" once the day has turned — a weekend's silence. */
  protected readonly since = computed(() => {
    const at = this.updatedAt();
    return at ? sinceFormat(at, this.line.clock()) : 'HH:mm';
  });

  protected readonly currencySymbol = computed(() => {
    const board = this.board();
    return board ? currencySymbol(this.locale, board.quoteCurrency) : '';
  });

  private readonly figures = boardFigures(this.locale);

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

  protected accent(group: ScreenGroup): string {
    return GROUP_ACCENT[group];
  }

  protected label(row: PriceScreenRowDto): string {
    return rowLabel(row, this.t);
  }

  protected price(row: PriceScreenRowDto, value: number | null): string | null {
    return this.figures(row, value);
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
