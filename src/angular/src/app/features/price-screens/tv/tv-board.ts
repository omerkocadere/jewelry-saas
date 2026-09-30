import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { PriceScreenDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';
import { BoardFigure } from '../board-figure';
import { boardView } from '../board-view';
import type { RowMove } from '../price-screen-rows';
import { boardLayout } from './board-layout';

/**
 * The board a customer reads from the door: the shop, the time, and its buy and sell prices.
 *
 * <p><b>Sized to fit, not to scroll.</b> A TV cannot be scrolled, so the type scales with the lines the
 * fullest column holds and the room the prices really have — measured by the stylesheet off the price
 * area itself, not guessed from the window — so a board of eight rows reads as large as the screen
 * allows, a board of thirty still fits, and no size of window pushes one into the header or the footer.
 * Two columns across a landscape screen, the short sections together against the long one; one down a
 * portrait screen.</p>
 *
 * <p><b>No figure when the line is cut.</b> A stale board — the TV hearing nothing, or the rate feed
 * gone quiet so that no row has a price — shows the one sentence a customer needs, ask for today's
 * price, and since when; never a number the market has since left.</p>
 */
@Component({
  selector: 'app-tv-board',
  imports: [BoardFigure, DatePipe],
  templateUrl: './tv-board.html',
  styleUrl: './tv-board.css',
})
export class TvBoard {
  readonly board = input.required<PriceScreenDto>();
  readonly stale = input.required<boolean>();
  readonly moves = input.required<ReadonlyMap<string, RowMove>>();
  readonly clock = input.required<Date>();

  protected readonly t = injectT();

  private readonly portrait = mediaQuerySignal('(orientation: portrait)');

  /** What the prices say, and when they come down — the app's own list reads the same view. */
  protected readonly view = boardView(this.board, this.stale, this.clock);

  /** The sections in their columns, and the figures the stylesheet sizes the type by — see `boardLayout`. */
  protected readonly layout = computed(() => boardLayout(this.view.groups(), this.portrait()));
}
