import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  AiStudioClient,
  AiStudioCreditsClient,
  AiStudioJobDto,
  AiStudioJobStatus,
  AiStudioPresetDto,
  AiStudioPresetsClient,
  PresetGroup,
} from '@core/api/api-client';
import { finalize, map, Subscription, switchMap, takeWhile, tap, timer } from 'rxjs';

const TERMINAL = new Set<AiStudioJobStatus>(['Completed', 'Failed']);
/** Minimum wait before the first poll — AI jobs always take several seconds, so polling at t=0 is a guaranteed wasted request. */
const POLL_INITIAL_DELAY_MS = 3_000;
const POLL_INTERVAL_MS = 2_000;

export interface PresetGroupView {
  /** Discriminator enum value identifying which preset category this group represents. */
  category: PresetGroup;
  presets: AiStudioPresetDto[];
}

/**
 * Component-scoped store for the AI Studio create-and-view flow:
 * loads the active preset catalog + the tenant's credit balance, submits a render job, and polls it to
 * completion. A TenantAdmin always queries their own tenant (id 0 → resolved from auth claims server-side).
 */
@Injectable()
export class AiStudioStore {
  private readonly jobs = inject(AiStudioClient);
  private readonly presetsClient = inject(AiStudioPresetsClient);
  private readonly credits = inject(AiStudioCreditsClient);
  private readonly destroyRef = inject(DestroyRef);

  // ─── Catalog ────────────────────────────────────────────────────────────
  private readonly presetsResource = rxResource({
    stream: () => this.presetsClient.getPresets(true),
  });

  readonly presets = computed(() => this.presetsResource.value() ?? []);
  readonly presetsLoading = computed(() => this.presetsResource.isLoading());
  readonly presetsError = computed(() => this.presetsResource.error() != null);

  /** Presets grouped by their category, each group preserving the server's sort order. */
  readonly presetGroups = computed<PresetGroupView[]>(() => {
    const byCategory = new Map<PresetGroup, PresetGroupView>();
    for (const preset of this.presets()) {
      let view = byCategory.get(preset.group);
      if (!view) {
        view = { category: preset.group, presets: [] };
        byCategory.set(preset.group, view);
      }
      view.presets.push(preset);
    }
    return [...byCategory.values()];
  });

  // ─── Balance ────────────────────────────────────────────────────────────
  private readonly balanceResource = rxResource({
    stream: () => this.credits.getBalance(0),
  });

  readonly balanceLoading = computed(() => this.balanceResource.isLoading());
  // Skip the intermediate `balance` computed — only totalCredits is consumed externally.
  readonly totalCredits = computed(() => this.balanceResource.value()?.totalCredits ?? 0);

  // ─── Job lifecycle ────────────────────────────────────────────────────────
  private pollSub?: Subscription;
  readonly isSubmitting = signal(false);
  readonly job = signal<AiStudioJobDto | null>(null);

  readonly isPolling = computed(() => {
    const job = this.job();
    return job != null && !TERMINAL.has(job.status);
  });

  readonly isCompleted = computed(() => this.job()?.status === 'Completed');
  readonly isFailed = computed(() => this.job()?.status === 'Failed');

  constructor() {
    this.destroyRef.onDestroy(() => this.pollSub?.unsubscribe());
  }

  /**
   * Queues a render job and wires up polling internally. The returned observable completes once the
   * create HTTP call finishes — subscribe only to handle errors. Polling runs independently until terminal.
   */
  submit(file: File, presetId: number, variationCount: number) {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.isSubmitting.set(true);
    return this.jobs.createJob(variationCount, presetId, { data: file, fileName: file.name }).pipe(
      tap((jobId) => this.startPolling(jobId)),
      finalize(() => this.isSubmitting.set(false)),
      map(() => undefined),
    );
  }

  /** Polls the given job on a delayed schedule until it reaches a terminal status. */
  private startPolling(jobId: number): void {
    this.pollSub?.unsubscribe();
    this.pollSub = timer(POLL_INITIAL_DELAY_MS, POLL_INTERVAL_MS)
      .pipe(
        switchMap(() => this.jobs.getJob(jobId)),
        // Keep emitting up to and including the first terminal status (inclusive), then complete.
        takeWhile((job) => !TERMINAL.has(job.status), true),
      )
      .subscribe({
        next: (job) => this.job.set(job),
        // On terminal status the balance changed (credits consumed or refunded on failure) — refresh.
        complete: () => this.balanceResource.reload(),
      });
  }

  /** Clears the current job and reloads the balance (a completed job consumed credits). */
  reset(): void {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.balanceResource.reload();
  }
}
