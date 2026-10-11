import { signal } from '@angular/core';
import type { MonoTypeOperatorFunction } from 'rxjs';
import { tap } from 'rxjs/operators';

/** Which question's last finished ask failed — see {@link failedAsk}. */
export interface FailedAsk<Q> {
  /**
   * Writes the verdict as an ask of `question` finishes — failed as it errors, not failed as it
   * answers — and lets the answer and the failure through untouched. Piped onto the request
   * itself, so the verdict is the request's own and nobody has to look for it to be written.
   */
  following<T>(question: Q): MonoTypeOperatorFunction<T>;

  /**
   * Whether `question` is the one whose last finished ask failed. Never true of no question.
   *
   * <p>A signal read: a computed that asks this follows the verdict as it is written.</p>
   */
  isOf(question: Q | undefined): boolean;
}

/**
 * The question whose last finished ask failed, for a price the screen says could not be read — a
 * tray's board, a line's quote — with a retry beside the sentence.
 *
 * <p><b>Written as an ask finishes, never read off the resource's status.</b> A status is about
 * the request there is now: a retry in flight is neither failed nor fine, so read then it cannot
 * say what the ask before it came to — and the sentence blinked out for the length of every retry.
 * And a verdict worked out only when somebody looks is as old as the last look: read for the first
 * time over another lock's first load, it carried the failure of the lock before.</p>
 *
 * <p><b>A verdict is about one question, and a question is the object that was asked.</b> The two
 * callers hand their resource one object per question and keep it until something it was built
 * from changes, so identity is "that very question": a retry asks the same object again and goes
 * on reading as failed until it lands; another valuable, another lock, or the same thing asked
 * anew as a tray or a dialog opens again is another object, and has not failed.</p>
 *
 * <p><b>One verdict at a time.</b> An ask that answers clears it whichever question it was for:
 * what is kept is the last ask to finish, not a history.</p>
 */
export function failedAsk<Q extends object>(): FailedAsk<Q> {
  const failed = signal<Q | undefined>(undefined);

  return {
    following: (question) =>
      tap({ next: () => failed.set(undefined), error: () => failed.set(question) }),
    isOf: (question) => question !== undefined && failed() === question,
  };
}
