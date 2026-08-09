import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type { AiStudioJobDto, AiStudioJobStatus } from '@core/api/models';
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
