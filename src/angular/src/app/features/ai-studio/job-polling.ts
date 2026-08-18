import { HttpContext } from '@angular/common/http';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type { AiStudioJobDto, AiStudioJobStatus } from '@core/api/models';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { exhaustMap, Observable, retry, takeWhile, timer } from 'rxjs';

/** Minimum wait before the first poll — AI jobs always take several seconds, so polling at t=0 is a guaranteed wasted request. */
const POLL_INITIAL_DELAY_MS = 3_000;
const POLL_INTERVAL_MS = 2_000;

const TERMINAL = new Set<AiStudioJobStatus>(['Completed', 'Failed']);

/**
 * Polls an AI Studio job (render, edit, or upscale — they all share the same job/status model) on a delayed
 * schedule until it reaches a terminal status, retrying a transient poll failure a couple of times so one
 * failed GET can't freeze the flow. `exhaustMap` (not `switchMap`): a retrying poll needs ~2×POLL_INTERVAL_MS
 * to exhaust its retries and error, which is longer than the timer's tick. `switchMap` would cancel the
 * in-flight retry every tick, so a persistent outage would never propagate an error to the caller. `exhaustMap`
 * ignores ticks while a poll is in flight, letting each poll run to completion (success) or terminal failure.
 * Emits every polled status up to and including the first terminal one, then completes; a persistent poll
 * failure after retries are exhausted errors the observable — the job likely still finished server-side, so
 * callers should treat that as "lost track of it," not "it failed."
 */
export function pollJobUntilTerminal$(
  client: AiStudioService,
  jobId: number,
): Observable<AiStudioJobDto> {
  return timer(POLL_INITIAL_DELAY_MS, POLL_INTERVAL_MS).pipe(
    exhaustMap(() => client.getJob(jobId).pipe(retry({ count: 2, delay: POLL_INTERVAL_MS }))),
    takeWhile((job) => !TERMINAL.has(job.status), true),
  );
}

/**
 * Reads the caller's own in-flight job, once. A `void` emission is the endpoint's 204 — nothing of theirs is
 * running.
 *
 * Two screens resume a job after the page lost its state: the create canvas (`AiStudioStore`) and the library's
 * Print/4K tracker. They ask the same QUESTION and answer it with different rules — the canvas adopts any kind,
 * the tracker only an Upscale — so the question lives here, beside the poll it always leads into, and the rules
 * stay with the screen that owns them. Previously each spelled out the suppression context for itself, which is
 * how the two could have drifted on what "nothing is running" even means.
 *
 * Failures are suppressed at the interceptor (`'all'`, not just `'fields'`) rather than toasted: a recovery that
 * failed leaves exactly the screen the user would have seen anyway, so a banner would add noise and no options.
 * The error still reaches the subscriber, which is expected to ignore it.
 */
export function activeJob$(client: AiStudioService): Observable<AiStudioJobDto | void> {
  return client.getActiveJob({ context: new HttpContext().set(SUPPRESS_ERRORS, 'all') });
}
