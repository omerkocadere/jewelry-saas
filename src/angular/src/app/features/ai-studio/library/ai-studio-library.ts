import { HttpContext } from '@angular/common/http';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type { AiStudioLibraryItemDto, GetLibraryParams, ProductSearchDto } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { ConfirmDialogHelper, InfiniteScroll, TableState, ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog, FilterPanel, ImagePreview, PageHeader, UserName } from '@shared/ui';
import { IMAGE_MAX_COUNT } from '@shared/utils/image-compression';
import { AutoComplete, AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import {
  catchError,
  debounceTime,
  EMPTY,
  finalize,
  groupBy,
  mergeMap,
  Subject,
  switchMap,
  tap,
} from 'rxjs';
import { AiStudioDirectionCatalog } from '../ai-studio-direction-catalog';
import { DownloadMenu } from '../download-menu/download-menu';
import { pollJobUntilTerminal$ } from '../job-polling';
import { productDisplayLabel } from '../product-label';

const PAGE_SIZE = 24;

/**
 * Rendered-variation library (S4): an infinite-scroll gallery of the tenant's generated assets with
 * per-item export (six sizes, free — via the shared {@link DownloadMenu}), delete, and link-to-product.
 * Pages are accumulated via the shared {@link TableState} so a scroll sentinel can fetch the next page
 * without paginator clicks, and the running total is surfaced in the header. Each tile uses
 * {@link ImagePreview} so a click opens a full-size preview. Linking copies the variation into a
 * product's gallery (0 credits).
 */
@Component({
  selector: 'app-ai-studio-library',
  imports: [
    AppDialog,
    RouterLink,
    SIGNAL_FORM,
    ButtonModule,
    PageHeader,
    FilterPanel,
    Card,
    ImagePreview,
    InfiniteScroll,
    DownloadMenu,
    Message,
    Skeleton,
    AutoComplete,
    SelectModule,
    Tag,
    Tooltip,
    UserName,
  ],
  providers: [TableState],
  templateUrl: './ai-studio-library.html',
})
export class AiStudioLibrary {
  private readonly client = inject(AiStudioService);
  private readonly products = inject(ProductsService);
  protected readonly lookup = inject(LookupData);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // Infinite-scroll paging is driven by the shared TableState: it accumulates pages, tracks the
  // running total, and exposes hasMore()/status() to gate the scroll sentinel.
  protected readonly library = inject(TableState<AiStudioLibraryItemDto>);

  /** The ONE shared download popup for the whole grid — never one per tile. The grid is unbounded
   *  infinite-scroll (TableState accumulates every loaded page, no virtualization), so each tile's download
   *  button calls `downloadMenu().open($event, asset.id, downloadFilenameStem(asset))` against this single
   *  instance instead of the template owning one `<app-download-menu>` per row. */
  protected readonly downloadMenu = viewChild.required<DownloadMenu>('downloadMenuEl');

  /** Richer filename than the shared component's `ai-studio-{id}` default — the library's DTO carries the
   *  job/variation pair, so downloads stay traceable back to the render that produced them. */
  protected downloadFilenameStem(asset: AiStudioLibraryItemDto): string {
    return `ai-studio-${asset.jobId}-v${asset.variationNumber}`;
  }

  // ── Library filters (one signal form; TableState re-queries on every change) ────────────────────
  /** Creative-direction options for the filter dropdown — the same shared, error-guarded catalog the create
   *  page's tile grid reads, so the list is fetched once rather than per page. The catalog suppresses its own
   *  error toast on the contract that every consumer surfaces the failure inline, so `error` is read here too:
   *  `directions` collapses to `[]` on failure, which would otherwise render as an ordinary empty dropdown. */
  private readonly directionCatalog = inject(AiStudioDirectionCatalog);
  protected readonly directions = this.directionCatalog.directions;
  protected readonly directionsError = this.directionCatalog.error;

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared arrays alias the next one's.
  private static filterDefaults() {
    return {
      creativeDirectionKey: null as string | null,
      createdByUserIds: [] as number[],
      // Nullable, not `false`: `null` is how every filter here says "unset". A default of `false`
      // would count toward the active-filter badge and ride along as `FavoritesOnly=false`.
      favoritesOnly: null as boolean | null,
    };
  }

  /** The model *is* the criteria — `connectSource` takes a plain Signal, so no bridge is needed.
   *  favoritesOnly lives here too (not a standalone signal) so the header toggle flows through the
   *  same criteria as the dropdowns — one refetch path, no manual reload(). */
  private readonly criteria = signal(AiStudioLibrary.filterDefaults());
  protected readonly filterForm = form(this.criteria);

  /** Drives the header toggle's pressed state and the unstar-while-filtered reload below. Narrowed to a plain
   *  boolean: `criteria` keeps the tri-state (`null` = unset, so it never rides along as `FavoritesOnly=false`),
   *  but nothing downstream of this wants it — and `aria-pressed` silently drops the attribute on `null`. */
  protected readonly favoritesOnly = computed(() => this.criteria().favoritesOnly === true);

  /**
   * Optimistic star state keyed by asset id. TableState owns an immutable accumulated list with no per-item
   * patch API, and mutating a DTO in place wouldn't trigger change detection (zoneless). So the star reads
   * `override ?? asset.isFavorite`: the toggle flips the override instantly (no reload, no scroll jump), and the
   * override stays consistent with the server value on the next fetch.
   */
  private readonly favoriteOverrides = signal(new Map<number, boolean>());

  /**
   * Ids removed from view without a `reload()`. `reload()` restarts accumulation at page 1 (see
   * {@link TableState.accumulatedItems}) — right for an edit, but for this infinite-scroll grid it
   * discards every page past the first and collapses the grid back down to one page's worth of
   * tiles, which snaps the scrollbar to a position far above wherever the user had scrolled to.
   * Hiding the row locally keeps every already-loaded page, and the scroll position, exactly where
   * they were.
   */
  private readonly deletedAssetIds = linkedSignal<unknown, Set<number>>({
    // Cleared whenever the criteria change, because that is exactly when the server re-queries from page 1 and
    // its own `totalCount` already excludes these rows. Carrying the set across that boundary made `subtitle`
    // subtract them a second time — and if the new filter never contained them, subtract rows that were never
    // in the count at all. The stale count then stuck for the rest of the session.
    source: this.criteria,
    computation: () => new Set<number>(),
  });

  /** {@link library}'s accumulated items with locally-deleted ones filtered out. What the grid renders. */
  protected readonly visibleItems = computed(() =>
    this.library.accumulatedItems().filter((asset) => !this.deletedAssetIds().has(asset.id)),
  );

  /** Initial page is still loading and nothing has been accumulated yet → show the skeleton grid. */
  protected readonly initialLoading = computed(
    () => this.library.status() === 'loading' && this.library.accumulatedItems().length === 0,
  );

  /**
   * Page-header subtitle: the base tagline, plus a running total of every variation the tenant has
   * generated once at least one exists. Folded into one string because <app-page-header> takes a plain
   * subtitle input (it owns the title/subtitle layout, so the header markup stays consistent app-wide).
   */
  protected readonly subtitle = computed(() => {
    const base = this.t('aiStudio.subtitle');
    const total = this.library.totalCount() - this.deletedAssetIds().size;
    return total > 0
      ? `${base}  ${this.t('aiStudio.library.totalGenerated', { count: total })}`
      : base;
  });

  // ── Link-to-product dialog state ──────────────────────────────────────────
  protected readonly linkDialogVisible = signal(false);
  protected readonly linkTarget = signal<AiStudioLibraryItemDto | null>(null);
  protected readonly imageMaxCount = IMAGE_MAX_COUNT;

  /**
   * Free-text product search behind the link dialog's autocomplete. A resource, not a hand-rolled
   * subscribe: `params` is the reactive half, so a slow response for an abandoned query can no longer
   * land on top of a newer one, and there is no subscription left to tear down. Undefined query ⇒ idle,
   * which is also how the list empties when the dialog reopens.
   */
  private readonly productQuery = signal<string | undefined>(undefined);

  private readonly productSearchResource = rxResource({
    params: () => this.productQuery(),
    stream: ({ params }) => this.products.searchProducts({ term: params }),
  });

  protected readonly productSuggestions = computed<ProductSearchDto[]>(() =>
    this.productSearchResource.hasValue() ? this.productSearchResource.value() : [],
  );

  /** Re-seeded on every open, so last time's pick never greets the next asset. `linkedSignal` and
   *  not an effect: Angular asks outright to *"avoid using effects for propagation of state
   *  changes"*. The touched/dirty half is `ResetOnDialogClose`'s, in the `SIGNAL_FORM` bundle. */
  private readonly link = linkedSignal({
    source: this.linkDialogVisible,
    computation: () => ({ product: null as ProductSearchDto | null }),
  });

  protected readonly linkForm = form(
    this.link,
    (path) => {
      requiredWhenTouched(path.product);
    },
    {
      submission: {
        action: async (field) => {
          const asset = this.linkTarget();
          const { product } = this.link();

          // Both are set while the dialog is open: `openLinkDialog` stores the target, and
          // `submit()` touches the tree before reading validity, so an unpicked product blocks this.
          const failure = await submitToApi(field, (o) =>
            this.client.linkAssetToProduct(asset!.id, { productId: product!.id }, o),
          );
          if (failure) return failure;

          this.toast.success(this.t('aiStudio.library.linkSuccess'));
          this.linkDialogVisible.set(false);
          return undefined;
        },
      },
    },
  );

  /** Skeleton placeholder count while the first page loads. */
  protected readonly skeletons = Array.from({ length: 10 });

  constructor() {
    // Any filter change goes back to page 1, and the accumulator restarts when page 1 arrives, so
    // infinite scroll stays correct. 200ms debounce — the toggles here have no free-text field.
    this.library.withPageSize(PAGE_SIZE).connectSource({
      criteria: this.criteria,
      debounceMs: 200,
      clear: () => this.criteria.set(AiStudioLibrary.filterDefaults()),
      params: (f, page): GetLibraryParams => ({
        ...page,
        FavoritesOnly: f.favoritesOnly,
        CreativeDirectionKey: f.creativeDirectionKey,
        CreatedByUserIds: f.createdByUserIds,
      }),
      // Toast suppressed: the grid renders this failure inline as a <p-message>, so without it one
      // failed page hits the user twice.
      fetch: (params) =>
        this.client.getLibrary(params, {
          context: new HttpContext().set(SUPPRESS_ERRORS, 'all'),
        }),
    });

    this.favoriteToggle$
      .pipe(
        groupBy((intent) => intent.id),
        mergeMap((group$) =>
          group$.pipe(
            debounceTime(AiStudioLibrary.FAVORITE_DEBOUNCE_MS),
            switchMap(({ id, next }) =>
              this.client.setAssetFavorite(id, { isFavorite: next }).pipe(
                tap(() => {
                  // Unstarring while the favorites-only filter is active removes the item from the result
                  // set — reload so the tile actually drops out (rather than lingering unstarred).
                  if (this.favoritesOnly() && !next) this.library.reload();
                }),
                catchError(() => {
                  this.setOverride(id, !next); // revert; the global interceptor shows the error toast
                  return EMPTY;
                }),
              ),
            ),
          ),
        ),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe();
  }

  /** Effective star state for a tile — the optimistic override wins over the last-fetched server value. */
  protected isFavorite(asset: AiStudioLibraryItemDto): boolean {
    return this.favoriteOverrides().get(asset.id) ?? asset.isFavorite;
  }

  /** "Generate in this style": open the create page reproducing this asset's recipe on a new product upload.
   * The id rides in the URL (survives refresh); the thumbnail rides in navigation state (best-effort banner). */
  protected useStyle(asset: AiStudioLibraryItemDto): void {
    this.router.navigate(['/ai-studio'], {
      queryParams: { recipeFrom: asset.id },
      state: { recipeThumb: asset.url },
    });
  }

  /** Iterate-edit ("Düzenle"): open the create page in edit mode — one instructed change on this variation,
   * for one variation's credits. Only the id rides along; the page re-resolves the asset server-side. */
  protected editImage(asset: AiStudioLibraryItemDto): void {
    this.router.navigate(['/ai-studio'], { queryParams: { editFrom: asset.id } });
  }

  // ── Print/4K ("4K Baskı") ──────────────────────────────────────────────────
  /** Asset whose 4K job is in flight (drives the per-tile spinner and blocks a parallel second job). */
  protected readonly upscalingAssetId = signal<number | null>(null);

  /**
   * Print/4K in place: pixel-upscales this exact variation to a print-grade master — never a regeneration,
   * so the approved image is preserved. Charges a flat credit, hence the confirm dialog. The job runs
   * server-side like any render; the tile shows a spinner until it settles, then the gallery reloads and
   * the new 4K master appears at the top.
   */
  protected upscaleImage(asset: AiStudioLibraryItemDto): void {
    if (asset.isUpscale || this.upscalingAssetId() != null) return;

    this.confirm.confirmAction(
      () => {
        // Arm the in-flight guard SYNCHRONOUSLY, the moment the user accepts — before the request leaves.
        // Setting it inside the response `tap` (after the round-trip) left a latency-wide window where a
        // second accept slipped past the guard above and queued a duplicate paid job (double-charged credit).
        this.upscalingAssetId.set(asset.id);
        return this.client.createUpscaleJob({ sourceAssetId: asset.id }).pipe(
          tap({
            next: (jobId) => this.trackUpscale(jobId),
            // Release the guard if the create itself fails so the user can retry; on success trackUpscale's
            // finalize owns the release once polling ends.
            error: () => this.upscalingAssetId.set(null),
          }),
        );
      },
      {
        header: this.t('aiStudio.upscale.confirmTitle'),
        message: this.t('aiStudio.upscale.confirmMessage'),
        severity: 'info',
        acceptLabel: this.t('aiStudio.upscale.action'),
        acceptIcon: 'pi pi-expand',
        successMessage: this.t('aiStudio.upscale.queued'),
      },
    );
  }

  /** Polls the 4K job until terminal (shared poller — same cadence/retry contract as the create page's
   * store), then reloads the gallery so the master appears. On a lost poll the job keeps running
   * server-side — say so instead of claiming a failure. */
  private trackUpscale(jobId: number): void {
    pollJobUntilTerminal$(this.client, jobId)
      .pipe(
        finalize(() => this.upscalingAssetId.set(null)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (job) => {
          if (job.status === 'Completed') {
            this.toast.success(this.t('aiStudio.upscale.done'));
            this.library.reload();
          } else if (job.status === 'Failed') {
            this.toast.error(this.t('aiStudio.upscale.failed'));
          }
        },
        error: () => this.toast.warn(this.t('aiStudio.upscale.pollLost')),
      });
  }

  private static readonly FAVORITE_DEBOUNCE_MS = 400;

  /** Toggle intents feed here; grouped per-asset so a burst of clicks on ONE star debounces independently of
   * every other tile (plain debounceTime on a shared stream would let asset B's click reset asset A's timer
   * and swallow it). switchMap inside each group cancels a still-in-flight request if another debounced
   * toggle for the same asset lands before it resolves. */
  private readonly favoriteToggle$ = new Subject<{ id: number; next: boolean }>();

  /** Star/unstar a variation. Optimistic (instant, every click); the network call is debounced per-asset via
   * {@link favoriteToggle$} so rapid re-clicks collapse into one request reflecting the final state. */
  protected toggleFavorite(asset: AiStudioLibraryItemDto): void {
    const next = !this.isFavorite(asset);
    this.setOverride(asset.id, next);
    this.favoriteToggle$.next({ id: asset.id, next });
  }

  /** Toggle the favorites-only filter — writes the model; the table re-queries from page 1.
   *  Turning it off clears the field rather than setting `false`, so the filter goes back to unset. */
  protected toggleFavoritesFilter(): void {
    this.criteria.update((c) => ({ ...c, favoritesOnly: c.favoritesOnly ? null : true }));
  }

  private setOverride(id: number, value: boolean): void {
    this.favoriteOverrides.update((m) => new Map(m).set(id, value));
  }

  protected confirmDelete(asset: AiStudioLibraryItemDto): void {
    // Hides the tile locally instead of reload()ing — see `deletedAssetIds` for why a reload here
    // would snap the infinite-scroll grid, and the user's scroll position, back to the top.
    this.confirm.confirmDelete(() => this.client.deleteAsset(asset.id), {
      message: this.t('aiStudio.library.deleteConfirm'),
      onSuccess: () => this.deletedAssetIds.update((ids) => new Set(ids).add(asset.id)),
    });
  }

  // ── Link to product ────────────────────────────────────────────────────────
  protected openLinkDialog(asset: AiStudioLibraryItemDto): void {
    this.linkTarget.set(asset);
    this.productQuery.set(undefined);
    this.linkDialogVisible.set(true);
  }

  protected searchProducts(event: AutoCompleteCompleteEvent): void {
    this.productQuery.set(event.query?.trim() || undefined);
  }

  protected readonly productLabel = productDisplayLabel;

  protected isProductAtImageLimit(product: ProductSearchDto): boolean {
    return product.imageCount >= IMAGE_MAX_COUNT;
  }
}
