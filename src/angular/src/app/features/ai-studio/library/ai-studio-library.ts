import { Component, computed, DestroyRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, FormsModule, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  AiStudioClient,
  AiStudioLibraryItemDto,
  ProductsClient,
  ProductSearchDto,
} from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { controlSignal } from '@core/utils/form.utils';
import { IMAGE_MAX_COUNT } from '@core/utils/image-compression';
import { FilterPanel, PageHeader } from '@shared/ui';
import { AutoComplete, AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Dialog } from 'primeng/dialog';
import { ImageModule } from 'primeng/image';
import { Message } from 'primeng/message';
import { MultiSelectModule } from 'primeng/multiselect';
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
 * without paginator clicks, and the running total is surfaced in the header. Each tile uses `<p-image>`
 * so a click opens a full-size preview overlay. Linking copies the variation into a product's gallery
 * (0 credits).
 */
@Component({
  selector: 'app-ai-studio-library',
  imports: [
    RouterLink,
    FormsModule,
    ReactiveFormsModule,
    ButtonModule,
    PageHeader,
    FilterPanel,
    Card,
    ImageModule,
    InfiniteScroll,
    DownloadMenu,
    Message,
    Skeleton,
    Dialog,
    AutoComplete,
    SelectModule,
    MultiSelectModule,
    Tag,
    Tooltip,
  ],
  providers: [TableState],
  templateUrl: './ai-studio-library.html',
})
export class AiStudioLibrary {
  private readonly client = inject(AiStudioClient);
  private readonly products = inject(ProductsClient);
  protected readonly lookup = inject(LookupData);
  private readonly router = inject(Router);
  private readonly core = inject(CoreContext);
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

  // ── Library filters (one reactive form; TableState.withFilter drives every refetch) ─────────────
  /** Creative-direction options for the filter dropdown — the same shared, error-guarded catalog the create
   *  page's tile grid reads, so the list is fetched once rather than per page. */
  protected readonly directions = inject(AiStudioDirectionCatalog).directions;

  /** Every library filter in one form. createdByUserIds is a plain array control bound straight to a
   *  <p-multiSelect> of tenant users; favoritesOnly lives here too (not a standalone signal) so toggling
   *  it flows through withFilter like the others — one refetch path, no manual reload(). */
  protected readonly filterForm = new FormGroup({
    creativeDirectionKey: new FormControl<string | null>(null),
    createdByUserIds: new FormControl<number[] | null>(null),
    favoritesOnly: new FormControl<boolean>(false, { nonNullable: true }),
  });

  /** Read-only mirror of the favoritesOnly control for the template + the unstar-while-filtered logic. */
  protected readonly favoritesOnly = controlSignal(this.filterForm.controls.favoritesOnly);

  /**
   * Optimistic star state keyed by asset id. TableState owns an immutable accumulated list with no per-item
   * patch API, and mutating a DTO in place wouldn't trigger change detection (zoneless). So the star reads
   * `override ?? asset.isFavorite`: the toggle flips the override instantly (no reload, no scroll jump), and the
   * override stays consistent with the server value on the next fetch.
   */
  private readonly favoriteOverrides = signal(new Map<number, boolean>());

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
    const total = this.library.totalCount();
    return total > 0
      ? `${base}  ${this.t('aiStudio.library.totalGenerated', { count: total })}`
      : base;
  });

  // ── Link-to-product dialog state ──────────────────────────────────────────
  protected readonly linkDialogVisible = signal(false);
  protected readonly linkTarget = signal<AiStudioLibraryItemDto | null>(null);
  protected readonly productSuggestions = signal<ProductSearchDto[]>([]);
  protected readonly selectedProduct = signal<ProductSearchDto | null>(null);
  protected readonly linking = signal(false);
  protected readonly imageMaxCount = IMAGE_MAX_COUNT;

  /** Skeleton placeholder count while the first page loads. */
  protected readonly skeletons = Array.from({ length: 10 });

  /** Icon-button placeholder count in the skeleton's action row — matches the tile's usual button count
   * (edit, upscale, style, link, delete) so the row shape lines up with real cards. */
  protected readonly actionIconSkeletons = Array.from({ length: 5 });

  constructor() {
    // One reactive form → one refetch path. withFilter resets to page 1 on any change and TableState's
    // accumulator resets when page 1 arrives, so infinite scroll stays correct. 200ms debounce keeps the
    // favourites/direction toggles snappy (there is no free-text field here).
    this.library
      .withPageSize(PAGE_SIZE)
      .withFilter(this.filterForm, { debounceMs: 200 })
      .connectSource((f, args) =>
        this.client.getLibrary(f.favoritesOnly ?? false, f.creativeDirectionKey, f.createdByUserIds, ...args),
      );

    this.favoriteToggle$
      .pipe(
        groupBy((intent) => intent.id),
        mergeMap((group$) =>
          group$.pipe(
            debounceTime(AiStudioLibrary.FAVORITE_DEBOUNCE_MS),
            switchMap(({ id, next }) =>
              this.client.setAssetFavorite(id, next).pipe(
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

    this.core.confirm.confirmAction(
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
            this.core.msg.success(this.t('aiStudio.upscale.done'));
            this.library.reload();
          } else if (job.status === 'Failed') {
            this.core.msg.error(this.t('aiStudio.upscale.failed'));
          }
        },
        error: () => this.core.msg.warn(this.t('aiStudio.upscale.pollLost')),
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

  /** Toggle the favorites-only filter — sets the form control; withFilter re-queries from page 1. */
  protected toggleFavoritesFilter(): void {
    this.filterForm.controls.favoritesOnly.setValue(!this.favoritesOnly());
  }

  private setOverride(id: number, value: boolean): void {
    this.favoriteOverrides.update((m) => new Map(m).set(id, value));
  }

  protected confirmDelete(asset: AiStudioLibraryItemDto): void {
    // reload() restarts accumulation at page 1, so the deleted tile drops out of the grid — a
    // page-preserving refresh would only append and leave the stale tile on screen.
    this.core.confirm.confirmDelete(
      () => this.client.deleteAsset(asset.id).pipe(tap(() => this.library.reload())),
      { message: this.t('aiStudio.library.deleteConfirm') },
    );
  }

  // ── Link to product ────────────────────────────────────────────────────────
  protected openLinkDialog(asset: AiStudioLibraryItemDto): void {
    this.linkTarget.set(asset);
    this.selectedProduct.set(null);
    this.productSuggestions.set([]);
    this.linkDialogVisible.set(true);
  }

  protected searchProducts(event: AutoCompleteCompleteEvent): void {
    const query = event.query?.trim();
    if (!query) {
      this.productSuggestions.set([]);
      return;
    }
    this.products.searchProducts(query).subscribe({
      next: (results) => this.productSuggestions.set(results),
    });
  }

  protected readonly productLabel = productDisplayLabel;

  protected isProductAtImageLimit(product: ProductSearchDto): boolean {
    return product.imageCount >= IMAGE_MAX_COUNT;
  }

  protected confirmLink(): void {
    const asset = this.linkTarget();
    const product = this.selectedProduct();
    if (!asset || !product || this.linking()) return;

    this.linking.set(true);
    this.client
      .linkAssetToProduct(asset.id, product.id)
      .pipe(finalize(() => this.linking.set(false)))
      .subscribe({
        next: () => {
          this.core.msg.success(this.t('aiStudio.library.linkSuccess'));
          this.linkDialogVisible.set(false);
        },
      });
  }
}
