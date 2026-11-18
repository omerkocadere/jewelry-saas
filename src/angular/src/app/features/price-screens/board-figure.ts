import { Component, input } from '@angular/core';
import { injectT } from '@core/i18n';
import type { Move } from './price-screen-rows';

/**
 * One price on a board — a TV's or the app's list: the figure, or "ask" for a side the tenant does not
 * quote, with an arrow while it has just moved. The host lights the colour, since it owns the fade.
 *
 * <p><b>The arrow hangs off the figure's right edge, not the column's.</b> A column is as wide as its
 * longest figure and set right, so an arrow pinned to its edge would sit a whole figure away from a short
 * one ("88,84"). Out of flow, it never widens the column either; the last column's arrow falls into the
 * board's side padding.</p>
 *
 * <p>Sized by its host, each against the figure's own type: `--figure-move-gap` and `--figure-move-size`
 * place and scale the arrow, `--figure-ask-size` sets the "ask". The defaults are the app list's.</p>
 */
@Component({
  selector: 'app-board-figure',
  template: `
    @if (figure(); as value) {
      {{ value }}
    } @else {
      <span class="ask text-muted-color">{{ t('priceScreen.ask') }}</span>
    }
    @if (move() === 1) {
      <span class="move" aria-hidden="true">▲</span>
    } @else if (move() === -1) {
      <span class="move" aria-hidden="true">▼</span>
    }
  `,
  styles: `
    :host {
      position: relative;
      display: inline-block;
    }

    .move {
      position: absolute;
      left: 100%;
      top: 50%;
      margin-left: var(--figure-move-gap, 0.25em);
      font-size: var(--figure-move-size, 0.6em);
      line-height: 1;
      transform: translateY(-50%);
    }

    .ask {
      font-size: var(--figure-ask-size, var(--text-sm));
      font-weight: 400;
    }
  `,
})
export class BoardFigure {
  /** The figure as the board writes it, or `null` for a side the tenant does not quote. */
  readonly figure = input.required<string | null>();
  /** Which way it moved on the last board; nothing once the moment has passed. */
  readonly move = input<Move>();

  protected readonly t = injectT();
}
