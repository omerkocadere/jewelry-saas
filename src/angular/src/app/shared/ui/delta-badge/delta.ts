import { formatNumber } from '@angular/common';
import type { StatAccent } from '../stat-card/stat-accent';

/**
 * What a change badge says: which way a figure moved, by how much, and whether that is a verdict.
 *
 * Apart from the components that draw it because two of them do — the metric tile's badge and the
 * owner's panel, where every comparison line carries one — and both must round, sign and colour a
 * change the same way.
 */

/** Keyed by `Math.sign`. A dash for no movement: "unchanged" is a third state, and an arrow always
 *  implies movement. */
const DELTA_ICONS: Record<number, string> = {
  [-1]: 'pi-arrow-down',
  0: 'pi-minus',
  1: 'pi-arrow-up',
};

const DELTA_SIGNS: Record<number, string> = { [-1]: '-', 0: '', 1: '+' };

/**
 * How far a change has to move, in whole percent, before it is called good or bad.
 *
 * A shop's day is noisy: 9,7 gr against a usual 10 is a slow minute, not a bad day, and painting it
 * red teaches the jeweler to read past red. Inside the band the arrow and the sign still say which
 * way it went — only the verdict stays out of it, and the tile stays blue. Measured on the
 * *displayed* percentage, so "5%" is blue every time and "6%" is red or green every time, never two
 * identical labels in two colours.
 */
const FLAT_BAND_PERCENT = 5;

export type DeltaTone = 'up' | 'down' | 'flat';

/**
 * Which way a rounded percentage moved, or `flat` while it is inside the dead band — or while a
 * period still running has only fallen short so far.
 *
 * **A running period can prove it beat a normal one, never that it missed.** Sales only accumulate,
 * so a day already past a normal day's sales is a good day whatever the afternoon brings; a day at 30%
 * of a normal one at eleven in the morning is simply eleven in the morning. Painted red, today's
 * figures were red most of every trading day and the week's on its first day — the jeweler learns the
 * hour and learns to read past red. The arrow and the figure still say where it stands.
 */
export function toneOf(shown: number, running: boolean): DeltaTone {
  if (Math.abs(shown) <= FLAT_BAND_PERCENT) return 'flat';
  if (shown > 0) return 'up';

  return running ? 'flat' : 'down';
}

/** Blue is the reading with no verdict — a figure that did not move, or has nothing to move against. */
const TONE_ACCENT: Record<DeltaTone, StatAccent> = {
  up: 'success',
  down: 'error',
  flat: 'info',
};

/** The colour a verdict is drawn in. */
export function toneAccent(tone: DeltaTone): StatAccent {
  return TONE_ACCENT[tone];
}

/** What a change badge prints: its arrow, its figure, and the verdict the two add up to. */
export interface DeltaReading {
  icon: string;
  text: string;
  tone: DeltaTone;
}

/**
 * A percentage change as its arrow, figure and verdict — all read off one rounded percentage so they
 * cannot disagree: a change of 0,3% used to print "↑ +0%", an up arrow beside a number that says
 * nothing moved.
 *
 * The figure is built here rather than with `DecimalPipe`, which cannot prefix a sign.
 *
 * @param running The figure belongs to a period that has not ended — see {@link toneOf}.
 * @param lowerIsBetter A figure the shop wants down — cancellations, returns, days to the carrier: a
 *   rise is the bad verdict and a fall the good one. The arrow and the sign still follow the figure.
 */
export function deltaReading(
  change: number,
  running: boolean,
  locale: string,
  lowerIsBetter = false,
): DeltaReading {
  const shown = Math.round(change);
  const sign = Math.sign(shown);

  return {
    icon: DELTA_ICONS[sign],
    text: `${DELTA_SIGNS[sign]}${formatNumber(Math.abs(shown), locale, '1.0-0')}%`,
    tone: lowerIsBetter ? toneOfLowerIsBetter(shown, running) : toneOf(shown, running),
  };
}

/**
 * {@link toneOf} for a figure the shop wants down. A running period's cancellations only accumulate too, so here it is
 * the rise that is already proven and the fall that is not: 26 against a whole month's 1 is bad whatever the rest of
 * the month brings, while fewer so far says nothing yet.
 */
function toneOfLowerIsBetter(shown: number, running: boolean): DeltaTone {
  if (Math.abs(shown) <= FLAT_BAND_PERCENT) return 'flat';
  if (shown > 0) return 'down';

  return running ? 'flat' : 'up';
}
