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

/** What a press may say about a loss when the fiş goes out. */
export type LossAnswer =
  /** Nobody agreed to a loss: the fiş goes out plainly, and the server asks if there is one. */
  | { readonly kind: 'plain' }
  /** The owner agreed, and the lock the loss was worked out on still stands: sealed on it, agreed. */
  | { readonly kind: 'accepted'; readonly sealOn: string }
  /**
   * The owner agreed to a loss at a rate that is gone: the question closes and the fiş goes out
   * plainly on a live lock, so the server asks again with the loss as it is now — if there still is
   * one.
   */
  | { readonly kind: 'askAgain' };

/**
 * Whether the owner's "yes" to a loss may be sent, or the question has to be asked again.
 *
 * <p><b>A loss is a loss at one rate.</b> The figures the owner agreed to were worked out on the lock
 * the refused fiş carried, so the acceptance is good on that lock and no other. Sent on a later one it
 * would agree to a loss nobody was shown — the cost moved with the rate.</p>
 *
 * <p>The till keeps the same rule its own way (`PosScreen.complete`): a question whose rate has
 * lapsed is closed, and the basket is renewed before anything is sold. This dialog has no renewal to
 * send the seller to, so it sends the fiş again plainly and lets the server do the asking.</p>
 *
 * @param accepting The press is the owner's "yes" on the loss card, not "Nakit Sat".
 * @param askedOn The lock the open loss question was asked on, or null while none is open.
 * @param live The dialog's live lock (`RateLockHolder.liveId`), or null when it has none.
 */
export function lossAnswer(
  accepting: boolean,
  askedOn: string | null,
  live: string | null,
): LossAnswer {
  if (!accepting || askedOn === null) return { kind: 'plain' };

  return askedOn === live ? { kind: 'accepted', sealOn: askedOn } : { kind: 'askAgain' };
}
