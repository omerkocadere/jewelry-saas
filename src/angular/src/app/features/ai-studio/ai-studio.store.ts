import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  AiStudioChannel,
  AiStudioClient,
  AiStudioCreditsClient,
  AiStudioJobDto,
  AiStudioScenesClient,
  CompositionRole,
  JewelryType,
  VariationMode,
} from '@core/api/api-client';
import { map, Observable, Subscription, tap } from 'rxjs';
import { pollJobUntilTerminal$ } from './job-polling';

/** Exactly one render source: the upload path (browser-compressed file) or the product path ("üründen üret" —
 * an existing product gallery image, copied server-side, no re-upload; the backend also auto-fills the jewelry
 * type from the product's category when no hint is given). A union — not two independently-optional fields —
 * so the compiler enforces the exclusivity that used to be a doc comment only. */
export type RenderSource =
  | { file: File; sourceProductImageId?: never }
  | { file?: never; sourceProductImageId: number };

/** Exactly one scene selection: pick a catalog tile (with its creative levers), or reproduce a saved recipe's
 * style. The backend documents this as a real exclusivity (`SceneFamilyId` is ignored and the levers below
 * don't apply once `SourceRecipeAssetId` is set) — a union, not five independently-optional fields, so the
 * compiler enforces it the same way {@link RenderSource} enforces the file/product-image exclusivity. */
export type SceneSelection =
  | {
      sceneFamilyId: number;
      sourceRecipeAssetId?: never;
      /** Optional product-type hint (ring/necklace/…): activates type-aware presentation + identity locks.
       * Omitted (Unknown) composes type-neutral; auto-detection fills this in later phases. */
      jewelryType?: JewelryType;
      /** Omitted → the composer spreads the channel-ranked roles across the set. */
      pinnedRole?: CompositionRole;
      /** Explore (default) draws a different concrete scene per variation; Consistent holds one look. */
      mode?: VariationMode;
    }
  | {
      sceneFamilyId?: never;
      /** Recipe-reuse ("generate in this style"): the source library asset. The backend derives the scene
       * from it and reproduces its look — the scene tile + creative levers above don't apply. */
      sourceRecipeAssetId: number;
      jewelryType?: never;
      pinnedRole?: never;
      mode?: never;
    };

/** Everything the create flow needs to queue a render. */
export type SubmitRenderInput = RenderSource &
  SceneSelection & {
    channel: AiStudioChannel;
    variationCount: number;
    /** Free-text creative direction; blank/omitted otherwise. */
    userDirection?: string;
  };

/**
 * Component-scoped store for the AI Studio create-and-view flow:
 * loads the active scene tile catalog + the tenant's credit balance, submits a render job, and polls it to
 * completion. A TenantAdmin always queries their own tenant (id 0 → resolved from auth claims server-side).
 */
@Injectable()
export class AiStudioStore {
  private readonly jobs = inject(AiStudioClient);
  private readonly scenesClient = inject(AiStudioScenesClient);
  private readonly credits = inject(AiStudioCreditsClient);
  private readonly destroyRef = inject(DestroyRef);

  // ─── Catalog ────────────────────────────────────────────────────────────
  // The flat scene tile grid (playbook §5.5: flat grid, no nested groups — the server's SortOrder IS the layout).
  private readonly scenesResource = rxResource({
    stream: () => this.scenesClient.getScenes(true),
  });

  // hasValue() guards everywhere below: reading value() of an errored resource THROWS (ResourceValueError),
  // and these computeds are evaluated during template render — one failed request would take the whole page
  // down with it (seen live: a 403 on the balance call froze every control on the create page).
  readonly scenes = computed(() =>
    this.scenesResource.hasValue() ? this.scenesResource.value() : [],
  );
  readonly scenesLoading = computed(() => this.scenesResource.isLoading());
  readonly scenesError = computed(() => this.scenesResource.error() != null);

  // ─── Channels ───────────────────────────────────────────────────────────
  // Static publishing-channel catalog (aspect/tier/credit cost). Served from the backend so the cost the picker
  // shows is exactly what the create handler charges — no hardcoded, drift-prone copy on the client.
  private readonly channelsResource = rxResource({
    stream: () => this.jobs.getChannels(),
  });

  readonly channels = computed(() =>
    this.channelsResource.hasValue() ? this.channelsResource.value() : [],
  );
  readonly channelsLoading = computed(() => this.channelsResource.isLoading());
  readonly channelsError = computed(() => this.channelsResource.error() != null);

  // ─── Balance ────────────────────────────────────────────────────────────
  private readonly balanceResource = rxResource({
    stream: () => this.credits.getBalance(0),
  });

  readonly balanceLoading = computed(() => this.balanceResource.isLoading());
  // Skeleton ONLY on the very first load: loading with no value yet. A post-job reload keeps the prior value
  // (the resource holds it while refetching), so the balance never flashes back to a skeleton and then to a
  // number on every completed render.
  readonly balanceFirstLoad = computed(
    () => this.balanceResource.isLoading() && !this.balanceResource.hasValue(),
  );
  // Skip the intermediate `balance` computed — only totalCredits is consumed externally. On a failed load the
  // balance reads as 0: generate stays disabled and the global error interceptor has already toasted the cause.
  readonly totalCredits = computed(() =>
    this.balanceResource.hasValue() ? this.balanceResource.value().totalCredits : 0,
  );

  // ─── Job lifecycle ────────────────────────────────────────────────────────
  private pollSub?: Subscription;
  readonly job = signal<AiStudioJobDto | null>(null);
  /** Busy from submit until the job is terminal — one flag for the whole create→poll lifetime, so the generate
   *  button never re-enables mid-render (which would let the user double-submit and get double-charged). */
  readonly busy = signal(false);
  /** Polling gave up (network/server). The render still runs server-side and may land in the library, so the
   *  UI shows a "connection lost, check the library" state — not a misleading failure or a re-submittable blank. */
  readonly pollLost = signal(false);
  /** Variation count of the job just dispatched — drives how many skeleton cards the canvas shows while
   *  `job` is still null. Set once by {@link dispatch}, alongside `busy`/`pollLost`, so every submit path
   *  (render, edit, upscale) and {@link reset} share one owner instead of each caller hand-syncing a copy. */
  readonly lastSubmittedCount = signal<number | null>(null);
  /** True while the in-flight/finished job is a Print/4K upscale — its single result IS the 4K master, so
   *  the result card hides its own "4K" action (a second pass would charge a credit for zero gain). */
  readonly isUpscaleJob = signal(false);
  /** The finished job parked while the user is in iterate-edit mode. {@link suspendJob} stashes it so the
   *  edit-source view can own the canvas; {@link resumeJob} restores it on exit. */
  private readonly parkedJob = signal<AiStudioJobDto | null>(null);

  constructor() {
    this.destroyRef.onDestroy(() => this.pollSub?.unsubscribe());
  }

  /**
   * Queues a render job and wires up polling internally. The returned observable completes once the
   * create HTTP call finishes — subscribe only to handle errors. Polling runs independently until terminal.
   * The source picks the endpoint: a file goes through the multipart upload endpoint, a product gallery
   * image through the JSON `from-product` endpoint (the backend copies the stored photo, no re-upload).
   */
  submit(input: SubmitRenderInput) {
    // jewelryType/mode ride through as-is (undefined when omitted) on both paths — the backend's own
    // defaults (Unknown/Explore) apply server-side, so there is exactly one place they live.
    // sceneFamilyId is a required wire field on both endpoints, but the backend ignores it once
    // sourceRecipeAssetId is set — the `?? 0` here is that documented no-op, not a real value.
    const create$ =
      input.sourceProductImageId == null
        ? this.jobs.createJob(
            input.variationCount,
            input.sceneFamilyId ?? 0,
            input.channel,
            input.jewelryType,
            input.pinnedRole,
            input.mode,
            input.userDirection,
            input.sourceRecipeAssetId,
            { data: input.file, fileName: input.file.name },
          )
        : this.jobs.createJobFromProduct({
            productImageId: input.sourceProductImageId,
            variationCount: input.variationCount,
            sceneFamilyId: input.sceneFamilyId ?? 0,
            channel: input.channel,
            jewelryType: input.jewelryType,
            pinnedRole: input.pinnedRole,
            mode: input.mode,
            userDirection: input.userDirection,
            sourceRecipeAssetId: input.sourceRecipeAssetId,
          });

    return this.dispatch(create$, input.variationCount, false);
  }

  /**
   * Queues an iterate-edit job ("Düzenle"): one finished library asset + ONE instruction → a single edited
   * variation. Channel/type/cost are inherited from the source asset server-side, so this needs nothing else.
   * Same lifecycle contract as {@link submit}: subscribe only for errors; polling runs until terminal.
   */
  submitEdit(sourceAssetId: number, instruction: string) {
    return this.dispatch(this.jobs.createEditJob({ sourceAssetId, instruction }), 1, false);
  }

  /**
   * Queues a Print/4K upscale job ("4K Baskı"): the SAME image pixel-upscaled to a print-grade master —
   * never a regeneration, so the approved image is preserved exactly. Flat 1-credit cost, resolved
   * server-side. Same lifecycle contract as {@link submit}.
   */
  submitUpscale(sourceAssetId: number) {
    return this.dispatch(this.jobs.createUpscaleJob({ sourceAssetId }), 1, true);
  }

  /** Shared submit lifecycle: reset the canvas, flag busy, then create → poll. The returned observable
   *  completes once the create HTTP call finishes — subscribe only to handle errors; polling runs
   *  independently until terminal. `count`/`isUpscale` describe the job just dispatched, for the skeleton
   *  canvas and the 4K-action visibility — the single owner every submit path and {@link reset} share. */
  private dispatch(create$: Observable<number>, count: number, isUpscale: boolean) {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.pollLost.set(false);
    this.busy.set(true);
    this.lastSubmittedCount.set(count);
    this.isUpscaleJob.set(isUpscale);

    return create$.pipe(
      // Success → poll until terminal (busy stays true); create failure → clear busy so the user can retry.
      tap({ next: (jobId) => this.startPolling(jobId), error: () => this.busy.set(false) }),
      map(() => undefined),
    );
  }

  /** Polls the job on a delayed schedule until terminal; clears busy and refreshes the balance when it settles. */
  private startPolling(jobId: number): void {
    this.pollSub?.unsubscribe();
    this.pollSub = pollJobUntilTerminal$(this.jobs, jobId).subscribe({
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
    this.lastSubmittedCount.set(null);
    this.isUpscaleJob.set(false);
    this.balanceResource.reload();
  }

  /** Enter iterate-edit: park the current job so the edit-source view takes the canvas. Unlike {@link reset}
   *  this is a pure UI swap — nothing was spent — so it does NOT reload the balance or touch the poll/busy
   *  flags (edit is only reachable from a finished result, so there is no live poll to tear down). */
  suspendJob(): void {
    this.parkedJob.set(this.job());
    this.job.set(null);
  }

  /** Leave iterate-edit: restore the parked job — unless a submitted edit already took its place (job set),
   *  in which case the new result stays. Either way the park slot is cleared. */
  resumeJob(): void {
    if (this.job() == null) this.job.set(this.parkedJob());
    this.parkedJob.set(null);
  }
}
