import { HttpContext } from '@angular/common/http';
import { computed, DestroyRef, inject, signal, Service } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { AiStudioCreditsService } from '@core/api/ai-studio-credits/ai-studio-credits.service';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type { AiStudioChannel, AiStudioJobDto } from '@core/api/models';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { map, Observable, Subscription, tap } from 'rxjs';
import { AiStudioDirectionCatalog } from './ai-studio-direction-catalog';
import { activeJob$, pollJobUntilTerminal$ } from './job-polling';

/** Exactly one render source: the upload path (browser-compressed file) or the product path ("üründen üret" —
 * an existing product gallery image, copied server-side, no re-upload). Neither path sends a jewelry type: the
 * product path derives it from the product's category, the upload path leaves it Unknown for the vision planner
 * to backfill. A union — not two independently-optional fields — so the compiler enforces
 * the exclusivity that used to be a doc comment only. */
export type RenderSource =
  { file: File; sourceProductImageId?: never } | { file?: never; sourceProductImageId: number };

/** Exactly one direction selection: pick a creative direction tile, or reproduce a saved recipe's style. The
 * backend documents this as a real exclusivity (`creativeDirectionKey` is ignored once `sourceRecipeAssetId`
 * is set — the recipe already carries its own direction) — a union, not two independently-optional fields, so
 * the compiler enforces it the same way {@link RenderSource} enforces the file/product-image exclusivity. */
export type DirectionSelection =
  | {
      /** Omitted (blank) → the backend resolves "auto": it picks the direction itself. */
      creativeDirectionKey?: string;
      sourceRecipeAssetId?: never;
      sourceInspirationId?: never;
    }
  | {
      creativeDirectionKey?: never;
      /** Recipe-reuse ("generate in this style"): the source library asset. The backend derives the direction
       * from it and reproduces its look — the direction tile above doesn't apply. */
      sourceRecipeAssetId: number;
      sourceInspirationId?: never;
    }
  | {
      creativeDirectionKey?: never;
      sourceRecipeAssetId?: never;
      /** Gallery reproduce ("bunun gibi üret"): a curated inspiration. Same derivation as recipe-reuse, but
       * resolved against the platform-owned gallery — the two are mutually exclusive on the wire too, and the
       * backend validator rejects a request carrying both. */
      sourceInspirationId: number;
    };

/** Everything the create flow needs to queue a render. */
export type SubmitRenderInput = RenderSource &
  DirectionSelection & {
    channel: AiStudioChannel;
    variationCount: number;
    /** Free-text creative direction; blank/omitted otherwise. */
    userDirection?: string;
  };

/**
 * Component-scoped store for the AI Studio create-and-view flow:
 * loads the active creative direction catalog + the tenant's credit balance, submits a render job, and polls
 * it to completion. A TenantAdmin always queries their own tenant (id 0 → resolved from auth claims server-side).
 */
@Service({ autoProvided: false })
export class AiStudioStore {
  private readonly jobs = inject(AiStudioService);
  private readonly credits = inject(AiStudioCreditsService);
  private readonly destroyRef = inject(DestroyRef);

  // ─── Catalog ────────────────────────────────────────────────────────────
  // Re-exposed from the shared root-level catalog (the library filter reads the same instance) so the create
  // page's template keeps one store to talk to and the list is fetched once, not once per navigation.
  private readonly directionCatalog = inject(AiStudioDirectionCatalog);

  readonly directions = this.directionCatalog.directions;
  readonly directionsLoading = this.directionCatalog.loading;
  readonly directionsError = this.directionCatalog.error;

  // ─── Render catalog ─────────────────────────────────────────────────────
  // Everything the create flow may ask for: the publishing channels (aspect/tier/credit cost) AND the
  // variation range the create validator enforces. Both come from the backend for one reason — whatever this
  // page offers, the server has to accept. A hardcoded copy of either drifts silently and the jeweler meets
  // the drift as a rejected render.
  // Toast suppressed on the same contract as the direction catalog: the create page renders this failure
  // inline off `channelsError`, so without it one failed request hits the user twice.
  private readonly catalogResource = rxResource({
    stream: () =>
      this.jobs.getRenderCatalog({ context: new HttpContext().set(SUPPRESS_ERRORS, 'all') }),
  });

  /** The loaded catalog, or undefined. GUARDED: reading the value of an errored resource throws, and the
   *  template reads the channels on render — so an unguarded read turns a failed catalog request into a dead
   *  create page instead of the inline `channelsError` message this resource suppresses its toast for. */
  private readonly catalog = computed(() =>
    this.catalogResource.hasValue() ? this.catalogResource.value() : undefined,
  );

  /** The channel catalog: one entry per distinct shape. Drives the picker, and also resolves an existing
   *  asset's shape and cost (an iterate-edit inherits both from its source). */
  readonly channels = computed(() => this.catalog()?.channels ?? []);
  readonly channelsLoading = computed(() => this.catalogResource.isLoading());
  readonly channelsError = computed(() => this.catalogResource.error() != null);

  /** Retries for the two inline load failures the create page renders. */
  reloadChannels(): void {
    this.catalogResource.reload();
  }

  reloadDirections(): void {
    this.directionCatalog.reload();
  }

  /** Variation counts a new render may request. Empty until the catalog lands, so the picker renders nothing
   *  rather than guessing a range — the same reason the channel tiles wait for their costs. */
  readonly variationChoices = computed(() => {
    const catalog = this.catalog();
    if (!catalog) return [];
    const { minVariations, maxVariations } = catalog;
    return Array.from({ length: maxVariations - minVariations + 1 }, (_, i) => minVariations + i);
  });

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
  /** Facts about the job just dispatched — count/channel size the skeleton, isUpscale hides the result card's
   *  own "4K" action. One record so {@link dispatch} sets them atomically and {@link reset} clears them
   *  atomically; the three fields below are just named views onto it for callers. */
  private readonly lastSubmitted = signal<{
    count: number;
    isUpscale: boolean;
    channel: AiStudioChannel;
  } | null>(null);
  readonly lastSubmittedCount = computed(() => this.lastSubmitted()?.count ?? null);
  readonly isUpscaleJob = computed(() => this.lastSubmitted()?.isUpscale ?? false);
  readonly lastSubmittedChannel = computed(() => this.lastSubmitted()?.channel ?? null);
  /** The finished job parked while the user is in iterate-edit mode. {@link suspendJob} stashes it so the
   *  edit-source view can own the canvas; {@link resumeJob} restores it on exit. */
  private readonly parkedJob = signal<AiStudioJobDto | null>(null);

  /** Latched at destroy so {@link startPolling} can refuse to start. The create call is deliberately NOT
   *  cancelled when the page goes away — it spends a credit and must reach the server — so its response can
   *  land after this store is gone. Without this gate that late response would open a poll that nothing owns:
   *  `onDestroy` has already run, so no teardown is left to unsubscribe it, and it would keep issuing
   *  `GET /jobs/{id}` every two seconds for the rest of the session. */
  #destroyed = false;

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.#destroyed = true;
      this.pollSub?.unsubscribe();
      this.resumeSub?.unsubscribe();
    });

    this.resumeActiveJob();
  }

  // ─── Resume ───────────────────────────────────────────────────────────────
  private resumeSub?: Subscription;

  /**
   * Picks a render back up after the page lost its state. Everything that says "a render is running" —
   * {@link job}, {@link busy}, {@link lastSubmitted} and the poll subscription itself — lives only in this
   * store, and the store is component-scoped: a refresh, a new tab, or an app restart constructs a blank one
   * while the job keeps running server-side and the credits stay spent. Worse, the job id never existed
   * anywhere but the create response's callback, so nothing could poll for it again. The backend's
   * `jobs/active` read is what breaks that: it hands back the caller's own in-flight job, which is enough to
   * restore the indicators and re-enter the normal polling path.
   *
   * Best-effort by construction. Errors are suppressed rather than toasted (a recovery that failed leaves
   * exactly the blank create screen the user would have seen anyway, so a red banner would only add noise),
   * and no in-flight job simply means there is nothing to restore.
   */
  private resumeActiveJob(): void {
    this.resumeSub = activeJob$(this.jobs).subscribe({
      next: (active) => {
        // 204 → void: nothing of the caller's is running. Leave the create screen untouched.
        if (!active) return;

        // A submit fired while this read was in flight already owns the canvas — the user's fresh action
        // outranks a restored one, and adopting here would strand that submit's poll.
        if (this.busy() || this.job() != null) return;

        this.job.set(active);
        // Rebuilt from the job itself, not from a submit that happened in a page that no longer exists:
        // count and channel shape the pending skeletons, kind tells the result card whether this is a
        // Print/4K master rather than a variation set.
        this.lastSubmitted.set({
          count: active.variationCount,
          isUpscale: active.kind === 'Upscale',
          channel: active.channel,
        });
        this.busy.set(true);
        this.startPolling(active.id);
      },
      error: () => {
        // Deliberately silent — see the method doc.
      },
    });
  }

  /**
   * Queues a render job and wires up polling internally. The returned observable completes once the
   * create HTTP call finishes — subscribe only to handle errors. Polling runs independently until terminal.
   * The source picks the endpoint: a file goes through the multipart upload endpoint, a product gallery
   * image through the JSON `from-product` endpoint (the backend copies the stored photo, no re-upload).
   */
  submitRender(input: SubmitRenderInput) {
    // creativeDirectionKey blank (undefined) → the backend resolves "auto" rather than the client guessing
    // a direction. The jewelry type is never client-supplied: the product path derives it from the product's
    // category, the upload path leaves it to the planner's vision detection.
    const create$ =
      input.sourceProductImageId == null
        ? this.jobs.createJob(
            { file: input.file },
            {
              VariationCount: input.variationCount,
              Channel: input.channel,
              CreativeDirectionKey: input.creativeDirectionKey,
              UserDirection: input.userDirection,
              SourceRecipeAssetId: input.sourceRecipeAssetId,
              SourceInspirationId: input.sourceInspirationId,
            },
          )
        : this.jobs.createJobFromProduct({
            productImageId: input.sourceProductImageId,
            variationCount: input.variationCount,
            channel: input.channel,
            creativeDirectionKey: input.creativeDirectionKey,
            userDirection: input.userDirection,
            sourceRecipeAssetId: input.sourceRecipeAssetId,
            sourceInspirationId: input.sourceInspirationId,
          });

    return this.dispatch(create$, input.variationCount, false, input.channel);
  }

  /**
   * Queues an iterate-edit job ("Düzenle"): one finished library asset + ONE instruction → a single edited
   * variation. Channel/type/cost are inherited from the source asset server-side, so this needs nothing else
   * — `channel` is passed only so the skeleton canvas can reserve its shape; the caller reads it off the same
   * source asset. Same lifecycle contract as {@link submitRender}: subscribe only for errors; polling runs until terminal.
   */
  submitEdit(sourceAssetId: number, instruction: string, channel: AiStudioChannel) {
    return this.dispatch(
      this.jobs.createEditJob({ sourceAssetId, instruction }),
      1,
      false,
      channel,
    );
  }

  /**
   * Queues a Print/4K upscale job ("4K Baskı"): the SAME image pixel-upscaled to a print-grade master —
   * never a regeneration, so the approved image is preserved exactly. Flat 1-credit cost, resolved
   * server-side. `channel` is the source asset's, for the skeleton canvas. Same lifecycle contract as {@link submitRender}.
   */
  submitUpscale(sourceAssetId: number, channel: AiStudioChannel) {
    return this.dispatch(this.jobs.createUpscaleJob({ sourceAssetId }), 1, true, channel);
  }

  /** Shared submit lifecycle: reset the canvas, flag busy, stamp {@link lastSubmitted}, then create → poll.
   *  The returned observable completes once the create HTTP call finishes — subscribe only to handle errors;
   *  polling runs independently until terminal. */
  private dispatch(
    create$: Observable<number>,
    count: number,
    isUpscale: boolean,
    channel: AiStudioChannel,
  ) {
    this.pollSub?.unsubscribe();
    // Stashed so a create failure (network blip, transient 5xx) can restore whatever finished result was
    // showing — e.g. an upscale request that fails shouldn't wipe the already-rendered source it was upscaling.
    const previousJob = this.job();
    this.job.set(null);
    this.pollLost.set(false);
    this.busy.set(true);
    this.lastSubmitted.set({ count, isUpscale, channel });

    return create$.pipe(
      // Success → poll until terminal (busy stays true); create failure → restore the prior result and clear
      // busy so the user can retry.
      tap({
        next: (jobId) => this.startPolling(jobId),
        error: () => {
          this.busy.set(false);
          this.job.set(previousJob);
        },
      }),
      map(() => undefined),
    );
  }

  /** Polls the job on a delayed schedule until terminal; clears busy and refreshes the balance when it settles.
   *  Two callers reach here — {@link dispatch} for a fresh submit and {@link resumeActiveJob} for a restored
   *  one — so it tears down any earlier poll itself rather than trusting each caller to have done it. */
  private startPolling(jobId: number): void {
    // The create response outlived the page — see #destroyed. The job is queued and will finish server-side;
    // the user picks it up in the library.
    if (this.#destroyed) return;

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

  /** Clears the current job (including any parked-for-edit job — Start Over abandons that too, it must not
   *  resurface later via {@link resumeJob}) and reloads the balance (a completed job consumed credits). */
  reset(): void {
    this.pollSub?.unsubscribe();
    this.job.set(null);
    this.pollLost.set(false);
    this.busy.set(false);
    this.lastSubmitted.set(null);
    this.parkedJob.set(null);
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
