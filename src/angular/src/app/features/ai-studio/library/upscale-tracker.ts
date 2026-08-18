import { computed, DestroyRef, inject, Signal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { finalize, Observable, tap } from 'rxjs';
import { activeJob$, pollJobUntilTerminal$ } from '../job-polling';

/** What the library grid needs to render an in-flight Print/4K job. */
export interface UpscaleTracker {
  /** The asset whose 4K job is in flight, or null when nothing is running. Marks that one tile — the page
   *  banner can say a job is running but not which image it belongs to. */
  readonly pendingAssetId: Signal<number | null>;
  /** A 4K job is in flight. Drives the page banner and keeps every tile's 4K button disabled, so a second
   *  paid job can't be queued while one is still running. */
  readonly running: Signal<boolean>;
  /** Queues the job and starts tracking it. The returned observable is the create call alone, for the
   *  confirm dialog to own (its toast, its error handling); polling then runs to terminal independently. */
  start(sourceAssetId: number): Observable<number>;
}

/**
 * Print/4K job tracking for the library grid: queues the job, polls it to terminal, reloads the grid when the
 * master lands — and, the part a local signal cannot do, picks a running job back up after the page lost its
 * state.
 *
 * <b>Why this exists as its own unit.</b> The library used to hold this inline as one `upscalingAssetId`
 * signal, which made the whole in-progress state a 16px glyph inside one button of a 24-tile grid, and made a
 * refresh erase it: the job id lived only in the create response's callback, so nothing could poll for it
 * again, the grid never reloaded when the master landed, and — because the guard went with it — a second
 * accept queued a second PAID job on the same asset (the server only rejects upscaling a master, not a
 * duplicate of the same source). `AiStudioStore.resumeActiveJob` solved exactly this for the create page, and
 * both screens now go through the same `activeJob$` — literally one definition of the question, so the two can
 * no longer disagree about what "a job is running" means. What stays local is only the ADOPTION rule, which
 * genuinely differs: the canvas takes any kind, this takes an Upscale.
 *
 * Recovery is best-effort by construction: errors are swallowed rather than toasted (a failed recovery leaves
 * the plain grid the user would have seen anyway), and no in-flight job simply means there is nothing to
 * restore. Only an Upscale job is adopted — a render started on the create page belongs to that page's own
 * canvas, and `jobs/active` returns just the newest job, so a render queued after a 4K hides it here; the
 * job still finishes server-side and lands in the grid on the next load.
 *
 * @param onCompleted Runs once a tracked job completes — the grid reload that brings the new master into view.
 */
export function injectUpscaleTracker(onCompleted: () => void): UpscaleTracker {
  const client = inject(AiStudioService);
  const toast = inject(ToastHelper);
  const destroyRef = inject(DestroyRef);
  const t = injectT();

  const pendingAssetId = signal<number | null>(null);

  // Latched at destroy so `track` can refuse to start — see its own comment.
  let destroyed = false;
  destroyRef.onDestroy(() => {
    destroyed = true;
  });

  function track(jobId: number): void {
    // The create call is deliberately NOT cancelled when the page goes away — it spends a credit and must
    // reach the server — so its response can land after this tracker is gone. Registering a poll then would
    // hand `takeUntilDestroyed` an already-destroyed ref. Same latch, same reason, as AiStudioStore's
    // `#destroyed`: the job is queued and the user picks the master up on the next visit.
    if (destroyed) return;

    pollJobUntilTerminal$(client, jobId)
      .pipe(
        // Releases the guard however polling ends — completed, failed, or lost.
        finalize(() => pendingAssetId.set(null)),
        takeUntilDestroyed(destroyRef),
      )
      .subscribe({
        next: (job) => {
          if (job.status === 'Completed') {
            toast.success(t('aiStudio.upscale.done'));
            onCompleted();
          } else if (job.status === 'Failed') {
            toast.error(t('aiStudio.upscale.failed'));
          }
        },
        // The job keeps running server-side on a lost poll — say that, not that it failed.
        error: () => toast.warn(t('aiStudio.upscale.pollLost')),
      });
  }

  activeJob$(client)
    .pipe(takeUntilDestroyed(destroyRef))
    .subscribe({
      next: (active) => {
        // 204 → void: nothing of the caller's is running. A Render belongs to the create page's canvas.
        if (active?.kind !== 'Upscale' || active.sourceAssetId == null) return;
        // A click that fired while this read was in flight already owns the state; adopting over it would
        // strand that job's poll.
        if (pendingAssetId() !== null) return;

        pendingAssetId.set(active.sourceAssetId);
        track(active.id);
      },
      error: () => {
        // Deliberately silent — see the doc above.
      },
    });

  return {
    pendingAssetId,
    running: computed(() => pendingAssetId() !== null),
    start(sourceAssetId: number) {
      // Armed SYNCHRONOUSLY, before the request leaves. Arming on the response instead left a
      // latency-wide window where a second accept slipped past the guard and double-charged a credit.
      pendingAssetId.set(sourceAssetId);
      return client.createUpscaleJob({ sourceAssetId }).pipe(
        tap({
          // Release on a failed create so the user can retry; on success `track`'s finalize owns the release.
          next: (jobId) => track(jobId),
          error: () => pendingAssetId.set(null),
        }),
      );
    },
  };
}
