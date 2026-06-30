import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import {
  AiStudioClient,
  AiStudioExportFormat,
  AiStudioLibraryItemDto,
  JewelryFraming,
  ProductsClient,
  ProductSummaryDto,
} from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { PageHeader } from '@shared/ui';
import { MenuItem } from 'primeng/api';
import { AutoComplete, AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Dialog } from 'primeng/dialog';
import { ImageModule } from 'primeng/image';
import { Menu } from 'primeng/menu';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { Tooltip } from 'primeng/tooltip';
import { finalize, tap } from 'rxjs';

const PAGE_SIZE = 24;
const MAX_SUGGESTIONS = 10;
const EXPORT_FORMATS: readonly AiStudioExportFormat[] = [
  'Original',
  'Web2048',
  'Web1024',
  'Social1080',
  'Preview512',
  'Thumbnail256',
];

/**
 * Rendered-variation library (S4): an infinite-scroll gallery of the tenant's generated assets with
 * per-item export (six sizes, free), delete, and link-to-product. Pages are accumulated via the shared
 * {@link TableState} so a scroll sentinel can fetch the next page without paginator clicks, and the
 * running total is surfaced in the header. Each tile uses `<p-image>` so a click opens a full-size
 * preview overlay. Downloads fetch the (optionally resized) bytes via the generated client (which now
 * returns a binary FileResponse) and hand the blob to FileDownloadHelper to trigger a browser save.
 * Linking copies the variation into a product's gallery (0 credits).
 */
@Component({
  selector: 'app-ai-studio-library',
  imports: [
    RouterLink,
    FormsModule,
    ButtonModule,
    PageHeader,
    Card,
    ImageModule,
    InfiniteScroll,
    Menu,
    Message,
    Skeleton,
    Dialog,
    AutoComplete,
    Tooltip,
  ],
  providers: [TableState],
  templateUrl: './ai-studio-library.html',
})
export class AiStudioLibrary {
  private readonly client = inject(AiStudioClient);
  private readonly products = inject(ProductsClient);
  private readonly router = inject(Router);
  private readonly core = inject(CoreContext);
  protected readonly t = injectT();

  // Infinite-scroll paging is driven by the shared TableState: it accumulates pages, tracks the
  // running total, and exposes hasMore()/status() to gate the scroll sentinel.
  protected readonly library = inject(TableState<AiStudioLibraryItemDto>);

  private readonly activeAsset = signal<AiStudioLibraryItemDto | null>(null);
  protected readonly downloadMenu = viewChild.required<Menu>('downloadMenu');

  /** When true, the gallery shows only starred variations (server-side filter). */
  protected readonly favoritesOnly = signal(false);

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
      ? `${base} · ${this.t('aiStudio.library.totalGenerated', { count: total })}`
      : base;
  });

  // ── Link-to-product dialog state ──────────────────────────────────────────
  protected readonly linkDialogVisible = signal(false);
  protected readonly linkTarget = signal<AiStudioLibraryItemDto | null>(null);
  protected readonly productSuggestions = signal<ProductSummaryDto[]>([]);
  protected readonly selectedProduct = signal<ProductSummaryDto | null>(null);
  protected readonly linking = signal(false);

  /** Skeleton placeholder count while the first page loads. */
  protected readonly skeletons = Array.from({ length: 8 });

  constructor() {
    // getLibrary's trailing params are the standard [page, pageSize, orderBy, searchTerm] tuple;
    // presetId (first arg) is unused here — the library lists every variation, unfiltered.
    this.library
      .withPageSize(PAGE_SIZE)
      // favoritesOnly is read at fetch time; toggling it calls reload() to re-query from page 1. presetId is
      // unused here (the library lists every variation); the trailing args are [page, pageSize, orderBy, search].
      .connectSource((args) => this.client.getLibrary(this.favoritesOnly(), undefined, ...args));
  }

  /** Effective star state for a tile — the optimistic override wins over the last-fetched server value. */
  protected isFavorite(asset: AiStudioLibraryItemDto): boolean {
    return this.favoriteOverrides().get(asset.id) ?? asset.isFavorite;
  }

  /**
   * PrimeIcon per camera framing, for the gallery tile's framing badge — lets the jeweler scan shot types at a
   * glance. Keyed by the full {@link JewelryFraming} union so adding a framing is a compile error until mapped.
   */
  private static readonly FRAMING_ICONS: Record<JewelryFraming, string> = {
    Hero: 'pi-image',
    FlatLay: 'pi-th-large',
    Macro: 'pi-search-plus',
    Floating: 'pi-clone',
  };

  protected framingIcon(framing: JewelryFraming): string {
    return AiStudioLibrary.FRAMING_ICONS[framing];
  }

  /** "Generate in this style": open the create page reproducing this asset's recipe on a new product upload.
   * The id rides in the URL (survives refresh); the thumbnail rides in navigation state (best-effort banner). */
  protected useStyle(asset: AiStudioLibraryItemDto): void {
    this.router.navigate(['/ai-studio'], {
      queryParams: { recipeFrom: asset.id },
      state: { recipeThumb: asset.url },
    });
  }

  /** Star/unstar a variation. Optimistic (instant), reverts on error; drops the tile if it leaves the filter. */
  protected toggleFavorite(asset: AiStudioLibraryItemDto): void {
    const next = !this.isFavorite(asset);
    this.setOverride(asset.id, next);
    this.client.setAssetFavorite(asset.id, next).subscribe({
      // Unstarring while the favorites-only filter is active removes the item from the result set — reload so
      // the tile actually drops out (rather than lingering unstarred until the next manual refresh).
      next: () => {
        if (this.favoritesOnly() && !next) this.library.reload();
      },
      error: () => this.setOverride(asset.id, !next), // revert; the global interceptor shows the error toast
    });
  }

  /** Toggle the favorites-only filter and re-query from page 1 (connectSource reads the signal at fetch time). */
  protected toggleFavoritesFilter(): void {
    this.favoritesOnly.update((v) => !v);
    this.library.reload();
  }

  private setOverride(id: number, value: boolean): void {
    this.favoriteOverrides.update((m) => new Map(m).set(id, value));
  }

  protected readonly downloadItems = computed<MenuItem[]>(() => {
    const asset = this.activeAsset();
    if (!asset) return [];
    return EXPORT_FORMATS.map((format) => ({
      label: this.t('aiStudio.format.' + format),
      icon: 'pi pi-download',
      command: () => this.download(asset, format),
    }));
  });

  protected openDownloadMenu(event: Event, asset: AiStudioLibraryItemDto): void {
    this.activeAsset.set(asset);
    this.downloadMenu().toggle(event);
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
    // getProducts has many optional filters; only paging + searchTerm are relevant here.
    this.products
      .getProducts(
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        undefined,
        1,
        MAX_SUGGESTIONS,
        undefined,
        query,
      )
      .subscribe({ next: (result) => this.productSuggestions.set(result.items ?? []) });
  }

  /** Display label for a selected product (code, optionally with name). */
  protected productLabel(product: ProductSummaryDto): string {
    return product.productName ? `${product.code} — ${product.productName}` : product.code;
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

  private download(asset: AiStudioLibraryItemDto, format: AiStudioExportFormat): void {
    // The generated client returns a FileResponse (real Blob) now that the endpoint declares a binary
    // response schema; the auth cookie rides along via the global credentials interceptor.
    this.client.downloadAsset(asset.id, format).subscribe({
      next: (file) =>
        this.core.fileDownload.saveAs(
          file.data,
          `ai-studio-${asset.jobId}-v${asset.variationNumber}-${format}.webp`,
        ),
    });
  }
}
