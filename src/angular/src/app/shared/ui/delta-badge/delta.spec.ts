import { describe, expect, it } from 'vitest';
import { deltaReading, toneOf } from './delta';

/** The verdict a change badge paints its tile with — `DASHBOARD-THRESHOLDS.md` #15. */
describe('toneOf', () => {
  it('gives no verdict inside the 5% band, either way', () => {
    expect([5, -5, 0].map((shown) => toneOf(shown, false))).toEqual(['flat', 'flat', 'flat']);
  });

  it('calls a finished reading good or bad past the band', () => {
    expect(toneOf(6, false)).toBe('up');
    expect(toneOf(-6, false)).toBe('down');
  });

  it('never calls a running period bad — eleven in the morning is not a short day', () => {
    expect(toneOf(-70, true)).toBe('flat');
  });

  it('still calls a running period good once it has beaten a whole normal one', () => {
    expect(toneOf(12, true)).toBe('up');
  });
});

/** What a change badge prints — arrow, figure and verdict, all read off one rounded percentage. */
describe('deltaReading', () => {
  it('prints a signed whole percentage with the arrow that matches it', () => {
    expect(deltaReading(12.4, false, 'en-US')).toEqual({
      icon: 'pi-arrow-up',
      text: '+12%',
      tone: 'up',
    });
    expect(deltaReading(-41.6, false, 'en-US')).toEqual({
      icon: 'pi-arrow-down',
      text: '-42%',
      tone: 'down',
    });
  });

  it('never draws an arrow beside a figure that says nothing moved', () => {
    // 0,3% rounds to "0%". Read off the raw change it used to print "↑ +0%".
    expect(deltaReading(0.3, false, 'en-US')).toEqual({
      icon: 'pi-minus',
      text: '0%',
      tone: 'flat',
    });
  });

  it('keeps the arrow and the figure of a running shortfall, and withholds only the verdict', () => {
    expect(deltaReading(-70, true, 'en-US')).toEqual({
      icon: 'pi-arrow-down',
      text: '-70%',
      tone: 'flat',
    });
  });

  it('groups the figure the way the locale of the reader does', () => {
    expect(deltaReading(1250, false, 'en-US').text).toBe('+1,250%');
  });
});

/** A figure where less is better — cancellations, returns, days to the carrier. */
describe('deltaReading, lower is better', () => {
  it('calls a rise bad and a fall good, the arrow still following the figure', () => {
    expect(deltaReading(12, false, 'en-US', true)).toEqual({
      icon: 'pi-arrow-up',
      text: '+12%',
      tone: 'down',
    });
    expect(deltaReading(-30, false, 'en-US', true).tone).toBe('up');
  });

  it('keeps the 5% band', () => {
    expect(deltaReading(4, false, 'en-US', true).tone).toBe('flat');
  });

  it('calls a running period bad once it has passed a whole one, never good before it ends', () => {
    // Cancellations only accumulate: 26 against last month's 1 is already worse, whatever the rest of the month
    // brings; fewer so far proves nothing yet.
    expect(deltaReading(2500, true, 'en-US', true).tone).toBe('down');
    expect(deltaReading(-60, true, 'en-US', true).tone).toBe('flat');
  });
});
