/**
 * Whether the figure in the box is still the dialog's own suggestion — the live price it filled in —
 * rather than one the seller typed. Only a suggestion is read again when the rate lock runs out; a
 * typed figure is theirs and is never touched.
 */
export function holdsSuggestion(box: number | null, suggested: number | null): boolean {
  return suggested !== null && box === suggested;
}

/** What a re-asked live price does to a box that holds the suggestion. */
export type Reask =
  /** The price did not move: nothing to say, nothing to write. */
  | { readonly kind: 'same' }
  /** The price moved: write `box`, and tell the seller before anything is sold. */
  | { readonly kind: 'moved'; readonly box: number }
  /** Nothing quotes the piece now: empty the box and say so. */
  | { readonly kind: 'unpriced' };

/**
 * The outcome of asking the live price again on a new lock, for a box that holds `suggested`.
 *
 * <p><b>Unpriced empties the box.</b> The suggestion was priced on a lock that is gone, and a lock
 * that holds no rate for the piece gives the server no floor to stop it being sold there — so a
 * second tap must not be able to sell the stale figure.</p>
 */
export function reaskOutcome(suggested: number, now: number | null): Reask {
  if (now === null) return { kind: 'unpriced' };

  return now === suggested ? { kind: 'same' } : { kind: 'moved', box: now };
}
