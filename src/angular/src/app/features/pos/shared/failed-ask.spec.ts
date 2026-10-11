import { computed, signal } from '@angular/core';
import { Subject } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { failedAsk, type FailedAsk } from './failed-ask';

/** A question as the two callers ask one: an object, the same one for as long as nothing changed. */
interface Question {
  readonly rateLockId: string;
}

/** One ask of `question`, answered or failed when the test says. */
function ask(asks: FailedAsk<Question>, question: Question) {
  const request = new Subject<number>();
  const seen: { answers: number[]; failure?: unknown } = { answers: [] };

  request.pipe(asks.following(question)).subscribe({
    next: (answer) => seen.answers.push(answer),
    error: (failure: unknown) => (seen.failure = failure),
  });

  return {
    seen,
    answer: (figure: number) => request.next(figure),
    fail: (failure: unknown = new Error('offline')) => request.error(failure),
  };
}

/**
 * What a tray's board and a line's quote both say their failure from: the question whose last
 * finished ask failed. What is pinned here is when that is true of a question, and when it stops.
 */
describe('failedAsk', () => {
  it('holds of no question before any ask has finished, and never of no question', () => {
    const asks = failedAsk<Question>();
    const question: Question = { rateLockId: 'lock-1' };

    ask(asks, question);

    // Out, and not finished: nothing has failed.
    expect(asks.isOf(question)).toBe(false);
    expect(asks.isOf(undefined)).toBe(false);
  });

  it('holds of a question once its ask has failed, and hands the failure on untouched', () => {
    const asks = failedAsk<Question>();
    const question: Question = { rateLockId: 'lock-1' };
    const failure = new Error('offline');
    const first = ask(asks, question);

    first.fail(failure);

    expect(asks.isOf(question)).toBe(true);
    expect(first.seen.failure).toBe(failure);
  });

  it('goes on holding while that very question is asked again, and stops when a retry lands', () => {
    // The sentence does not blink out for the length of the retry: a status read then would say
    // neither failed nor fine.
    const asks = failedAsk<Question>();
    const question: Question = { rateLockId: 'lock-1' };
    ask(asks, question).fail();

    const retry = ask(asks, question);
    expect(asks.isOf(question)).toBe(true);

    retry.answer(40);

    expect(asks.isOf(question)).toBe(false);
    expect(retry.seen.answers).toEqual([40]);
  });

  it('goes on holding when the retry fails as well', () => {
    const asks = failedAsk<Question>();
    const question: Question = { rateLockId: 'lock-1' };
    ask(asks, question).fail();

    ask(asks, question).fail();

    expect(asks.isOf(question)).toBe(true);
  });

  it('is about the question that was asked: the same thing asked anew has not failed', () => {
    // A tray or a dialog opened again builds its question anew, and so does another lock: an
    // object that reads the same is still another ask.
    const asks = failedAsk<Question>();
    const question: Question = { rateLockId: 'lock-1' };
    ask(asks, question).fail();

    expect(asks.isOf({ rateLockId: 'lock-1' })).toBe(false);
    expect(asks.isOf({ rateLockId: 'lock-2' })).toBe(false);
    expect(asks.isOf(question)).toBe(true);
  });

  it('keeps one verdict, the last ask to finish: another question answered clears it', () => {
    const asks = failedAsk<Question>();
    const failed: Question = { rateLockId: 'lock-1' };
    const next: Question = { rateLockId: 'lock-2' };
    ask(asks, failed).fail();

    ask(asks, next).answer(41);

    expect(asks.isOf(failed)).toBe(false);
    expect(asks.isOf(next)).toBe(false);
  });

  it('moves to another question when that one fails after it', () => {
    const asks = failedAsk<Question>();
    const first: Question = { rateLockId: 'lock-1' };
    const second: Question = { rateLockId: 'lock-2' };
    ask(asks, first).fail();

    ask(asks, second).fail();

    expect(asks.isOf(first)).toBe(false);
    expect(asks.isOf(second)).toBe(true);
  });

  it('is followed by whoever reads it: a verdict written later is seen without asking again', () => {
    const asks = failedAsk<Question>();
    const onScreen = signal<Question | undefined>({ rateLockId: 'lock-1' });
    const failed = computed(() => asks.isOf(onScreen()));
    const first = ask(asks, onScreen()!);

    expect(failed()).toBe(false);

    first.fail();
    expect(failed()).toBe(true);

    // Another lock is another question, and its first read has not failed.
    onScreen.set({ rateLockId: 'lock-2' });
    expect(failed()).toBe(false);

    onScreen.set(undefined);
    expect(failed()).toBe(false);
  });
});
