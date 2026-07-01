import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  AiStudioChannel,
  AiStudioClient,
  AiStudioCreditsClient,
  AiStudioJobDto,
  AiStudioJobStatus,
  AiStudioPresetDto,
  AiStudioPresetsClient,
  AiStudioShotType,
  PresetGroup,
  SeasonalTheme,
} from '@core/api/api-client';
import { exhaustMap, map, retry, Subscription, takeWhile, tap, timer } from 'rxjs';

/** Everything the create flow needs to queue a render. Channel/shot/direction/theme drive the scene composer. */
export interface SubmitRenderInput {
  file: File;
  presetId: number;
  channel: AiStudioChannel;
  variationCount: number;
  /** Advanced flow only; omitted (Auto) in one-click. */
  shotType?: AiStudioShotType;
  /** Advanced flow free-text direction; blank/omitted otherwise. */
  userDirection?: string;
  /** Only meaningful for the seasonal "Campaign" preset; omitted otherwise. */
  seasonalTheme?: SeasonalTheme;
  /** Recipe-reuse ("generate in this style"): the source library asset. When set, the backend derives the
   * preset from it and reproduces its look — presetId is ignored (callers may pass 0). */
  sourceRecipeAssetId?: number;
}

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

  // ─── Channels ───────────────────────────────────────────────────────────
  // Static publishing-channel catalog (aspect/tier/credit cost). Served from the backend so the cost the picker
  // shows is exactly what the create handler charges — no hardcoded, drift-prone copy on the client.
  private readonly channelsResource = rxResource({
    stream: () => this.jobs.getChannels(),
  });

  readonly channels = computed(() => this.channelsResource.value() ?? []);
  readonly channelsLoading = computed(() => this.channelsResource.isLoading());
  readonly channelsError = computed(() => this.channelsResource.error() != null);

  // ─── Balance ────────────────────────────────────────────────────────────
  private readonly balanceResource = rxResource({
    stream: () => this.credits.getBalance(0),
  });

  readonly balanceLoading = computed(() => this.balanceResource.isLoading());
  // Skip the intermediate `balance` computed — only totalCredits is consumed externally.
  readonly totalCredits = computed(() => this.balanceResource.value()?.totalCredits ?? 0);

  // ─── Job lifecycle ────────────────────────────────────────────────────────
  private pollSub?: Subscription;
  readonly job = signal<AiStudioJobDto | null>(null);
  /** Busy from submit until the job is terminal — one flag for the whole create→poll lifetime, so the generate
   *  button never re-enables mid-render (which would let the user double-submit and get double-charged). */
  readonly busy = signal(false);
  /** Polling gave up (network/server). The render still runs server-side and may land in the library, so the
   *  UI shows a "connection lost, check the library" state — not a misleading failure or a re-submittable blank. */
  readonly pollLost = signal(false);

  constructor() {
    this.destroyRef.onDestroy(() => this.pollSub?.unsubscribe());
  }

  /**
   * Queues a render job and wires up polling internally. The returned observable completes once the
   * create HTTP call finishes — subscribe only to handle errors. Polling runs independently until terminal.
   */
  submit(input: SubmitRenderInput) {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.pollLost.set(false);
    this.busy.set(true);
    return this.jobs
      .createJob(
        input.variationCount,
        input.presetId,
        input.channel,
        input.shotType,
        input.userDirection,
        input.seasonalTheme,
        input.sourceRecipeAssetId,
        { data: input.file, fileName: input.file.name },
      )
      .pipe(
        // Success → poll until terminal (busy stays true); createJob failure → clear busy so the user can retry.
        tap({ next: (jobId) => this.startPolling(jobId), error: () => this.busy.set(false) }),
        map(() => undefined),
      );
  }

  /** Polls the job on a delayed schedule until terminal; clears busy and refreshes the balance when it settles. */
  private startPolling(jobId: number): void {
    this.pollSub?.unsubscribe();
    this.pollSub = timer(POLL_INITIAL_DELAY_MS, POLL_INTERVAL_MS)
      .pipe(
        // Retry a transient poll failure a couple of times so one failed GET can't freeze the flow.
        // `exhaustMap` (not `switchMap`): a retrying poll needs ~2×POLL_INTERVAL_MS to exhaust its
        // retries and error, which is longer than the timer's tick. `switchMap` would cancel the
        // in-flight retry every tick, so a persistent outage would never propagate an error and the
        // `pollLost` state would never surface. `exhaustMap` ignores ticks while a poll is in flight,
        // letting each poll run to completion (success) or terminal failure (→ pollLost).
        exhaustMap(() => this.jobs.getJob(jobId).pipe(retry({ count: 2, delay: POLL_INTERVAL_MS }))),
        // Emit up to and including the first terminal status, then complete.
        takeWhile((job) => !TERMINAL.has(job.status), true),
      )
      .subscribe({
        next: (job) => this.job.set(job),
        // Persistent failure: the render likely succeeded server-side, so flag pollLost (UI points to library)
        // instead of claiming a failure or resetting to a re-submittable blank.
        error: () => {
          this.busy.set(false);
          this.pollLost.set(true);
          this.balanceResource.reload();
        },
        complete: () => {
          this.busy.set(false);
          this.balanceResource.reload();
        },
      });
  }

  /** Clears the current job and reloads the balance (a completed job consumed credits). */
  reset(): void {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.pollLost.set(false);
    this.busy.set(false);
    this.balanceResource.reload();
  }
}
