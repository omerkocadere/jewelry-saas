import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import { lastValueFrom } from 'rxjs';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import { AiStudioInspirationsService } from '@core/api/ai-studio-inspirations/ai-studio-inspirations.service';
import type { AiStudioLibraryItemDto, GetLibraryParams, ProductSearchDto } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, InfiniteScroll, TableState, ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import {
  AppDialog,
  FilterPanel,
  ImagePreview,
  InfiniteScrollFooter,
  injectTenantUsers,
  LoadError,
  PageHeader,
  TenantAutocomplete,
  UserFilter,
} from '@shared/ui';
import { createBusyTracker } from '@shared/utils/busy-tracker';
import { IMAGE_MAX_COUNT } from '@shared/utils/image-compression';
import { AutoComplete, AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import { AiStudioDirectionCatalog } from '../ai-studio-direction-catalog';
import { AiStudioDownload } from '../ai-studio-download';
import { injectOptimisticFavorites } from '../optimistic-favorites';
import { productDisplayLabel } from '../product-label';
import { injectUpscaleTracker } from './upscale-tracker';

const PAGE_SIZE = 24;

/**
 * Rendered-variation library (S4): an infinite-scroll gallery of the tenant's generated assets with
 * per-item export (full-resolution JPEG, free — via {@link AiStudioDownload}), delete, and link-to-product.
 * Pages are accumulated via the shared {@link TableState} so a scroll sentinel can fetch the next page
 * without paginator clicks, and the running total is surfaced in the header. Each tile uses
 * {@link ImagePreview} so a click opens a full-size preview. Linking copies the variation into a
 * product's gallery (0 credits).
 *
 * <b>Two audiences, one page.</b> A SuperAdmin reaches it as a curator: the backend's tenant filter
 * is a no-op for them, so with no tenant chosen they see every tenant's renders at once, each tile
 * labelled with its owner and its asset id, narrowable by tenant and creator. Their tile actions are
 * deliberately just view, download and promote-to-gallery — every other action (edit, 4K, star,
 * link, delete) writes to the owning tenant's data or spends its credits, and the endpoints behind
 * them stay on the tenant-only policy so the UI split is a convenience, not the security boundary.
 */
@Component({
  selector: 'app-ai-studio-library',
  imports: [
    AppDialog,
    AutoComplete,
    ButtonModule,
    Card,
    FilterPanel,
    ImagePreview,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    SelectModule,
    SIGNAL_FORM,
    Skeleton,
    Tag,
    TenantAutocomplete,
    Tooltip,
    UserFilter,
  ],
  providers: [TableState],
  templateUrl: './ai-studio-library.html',
})
export class AiStudioLibrary {
  private readonly client = inject(AiStudioService);
  private readonly products = inject(ProductsService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly inspirations = inject(AiStudioInspirationsService);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  // Infinite-scroll paging is driven by the shared TableState: it accumulates pages, tracks the
  // running total, and exposes hasMore()/status() to gate the scroll sentinel.
  protected readonly library = inject(TableState<AiStudioLibraryItemDto>);

  private readonly downloader = inject(AiStudioDownload);

  /** Full-resolution JPEG, no size prompt. The shared service owns the saved filename, so every download
   *  route in AI Studio produces the same name for the same image — see {@link AiStudioDownload}. */
  protected download(assetId: number): void {
    void this.downloader.download(assetId);
  }

  // ── Library filters (one signal form; TableState re-queries on every change) ────────────────────
  /** Creative-direction options for the filter dropdown — the same shared, error-guarded catalog the create
   *  page's tile grid reads, so the list is fetched once rather than per page. The catalog suppresses its own
   *  error toast on the contract that every consumer surfaces the failure inline, so `error` is read here too:
   *  `directions` collapses to `[]` on failure, which would otherwise render as an ordinary empty dropdown. */
  private readonly directionCatalog = inject(AiStudioDirectionCatalog);
  protected readonly directions = this.directionCatalog.directions;
  protected readonly directionsError = this.directionCatalog.error;

  /**
   * The retry that goes with {@link directionsError}.
   *
   * Re-exposed rather than reaching {@link directionCatalog} from the template: Angular 22 templates
   * see only `protected` and `public` members, so `(retry)="directionCatalog.reload()"` compiled
   * under `ng serve` and failed the production build outright — the one build nobody runs while
   * writing a template. Same shape as `directions` and `directionsError` above.
   */
  protected reloadDirections(): void {
    this.directionCatalog.reload();
  }

  // A factory, not a constant: `clear` hands the result straight to the model, so a shared object
  // would let one screen's cleared arrays alias the next one's.
  private static filterDefaults() {
    return {
      creativeDirectionKey: null as string | null,
      createdByUserIds: [] as number[],
      // Nullable, not `false`: `null` is how every filter here says "unset". A default of `false`
      // would count toward the active-filter badge and ride along as `FavoritesOnly=false`.
      favoritesOnly: null as boolean | null,
      // SuperAdmin only — a tenant caller never sees the control and the backend's global filter
      // pins them to their own rows regardless of what the field holds.
      tenantId: null as number | null,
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

  // ── SuperAdmin: browse the whole platform, narrow by tenant and creator ─────────────────────────
  /** Curator mode. Drives every branch below: the tenant/creator filters, the id and tenant badges,
   *  and the tile action split (view + download + promote, instead of the tenant's seven). */
  protected readonly isSuperAdmin = this.session.isSuperAdmin;

  protected readonly selectedTenantId = computed(() => this.criteria().tenantId);

  /** Users of whichever tenant is selected. For a tenant caller this resolves to `LookupData.users()`
   *  as before; for a SuperAdmin it fetches the chosen tenant's users, or falls back to a search
   *  autocomplete while no tenant is chosen — `LookupData.users()` is empty for them, which is why
   *  the old plain `<p-select [options]="lookup.users()">` could not stay. */
  protected readonly tenantUsers = injectTenantUsers(this.selectedTenantId);

  /**
   * Picking a tenant invalidates the creator filter — those ids name users of the tenant being left.
   * ONE model write, so one criteria change and one debounced refetch; two separate writes would
   * fire two requests. That is why the control is bound with `(valueChange)` and not `[formField]`.
   * Mirrors `product-list.onTenantChange`.
   */
  protected onTenantChange(tenantId: number | null): void {
    this.criteria.update((c) => ({ ...c, tenantId, createdByUserIds: [] }));
  }

  // ── Promote to / remove from the inspiration gallery (SuperAdmin) ───────────────────────────────

  /** Asset currently being promoted, so its button can spin and refuse a second click. A double-click would
   *  otherwise send two promotions; the server answers the loser with 409 AlreadyPromoted, but showing the
   *  curator an error for a stutter of the mouse is not an answer. */
  private readonly promoteTracker = createBusyTracker<number>();
  protected readonly promotingId = this.promoteTracker.busyId;

  /** Promote/remove actions taken this session, keyed by asset id, overriding the server's own
   *  `inspirationId` so a tile flips state the instant a curator acts instead of waiting on a reload.
   *  `null` means "removed this session" even if the server value (stale, from before the removal)
   *  still says otherwise. */
  private readonly inspirationOverrides = signal(new Map<number, number | null>());

  private inspirationIdFor(asset: AiStudioLibraryItemDto): number | null {
    const overrides = this.inspirationOverrides();
    return overrides.has(asset.id)
      ? (overrides.get(asset.id) ?? null)
      : (asset.inspirationId ?? null);
  }

  protected isPromoted(asset: AiStudioLibraryItemDto): boolean {
    return this.inspirationIdFor(asset) !== null;
  }

  /**
   * Promotes a tile into the gallery in one click. There is deliberately no dialog: the only field it ever
   * carried was a free-text direction that opened blank every time, and the caption and note are better written
   * on the curation screen, where the curator is looking at the tile they are naming. The new inspiration lands
   * at gallery position 1.
   *
   * `lastValueFrom`, not a resource: a resource aborts its in-flight load when its injection context dies, so
   * navigating away mid-promote would cancel the write with the server state unknown.
   */
  protected promote(asset: AiStudioLibraryItemDto): Promise<void> {
    return this.promoteTracker.run(asset.id, async () => {
      try {
        const inspirationId = await lastValueFrom(
          this.inspirations.promoteAsset({ sourceAssetId: asset.id }),
        );
        this.inspirationOverrides.update((m) => new Map(m).set(asset.id, inspirationId));
        this.toast.success(this.t('aiStudio.library.promoteSuccess'));
      } catch {
        // Toasted by the global interceptor — e.g. 409 AlreadyPromoted when another admin promoted this
        // asset first.
      }
    });
  }

  /** Un-promotes a tile already in the gallery. Same soft-delete the curation admin page's row action
   *  uses (`AiStudioInspirationsService.deleteInspiration`) — this is the same underlying row, reached
   *  from the other side. */
  protected removeFromInspiration(asset: AiStudioLibraryItemDto): void {
    const inspirationId = this.inspirationIdFor(asset);
    if (inspirationId === null) return;

    this.confirm.confirmDelete(() => this.inspirations.deleteInspiration(inspirationId), {
      message: this.t('aiStudioInspirations.deleteMessage'),
      successMessage: this.t('aiStudioInspirations.deleted'),
      onSuccess: () => this.inspirationOverrides.update((m) => new Map(m).set(asset.id, null)),
    });
  }

  /** Optimistic star state + the debounced per-asset write — the same helper the inspiration grid uses. */
  private readonly favorites = injectOptimisticFavorites(
    (id, next) => this.client.setAssetFavorite(id, { isFavorite: next }),
    // Unstarring while the favorites-only filter is active removes the asset from the result set —
    // reload so the tile actually drops out (rather than lingering unstarred).
    (_id, next) => {
      if (this.favoritesOnly() && !next) this.library.reload();
    },
  );

  /**
   * Ids removed from view without a `reload()`. `reload()` restarts accumulation at page 1 (see
   * {@link TableState.accumulatedItems}) — right for an edit, but for this infinite-scroll grid it
   * discards every page past the first and collapses the grid back down to one page's worth of
   * tiles, which snaps the scrollbar to a position far above wherever the user had scrolled to.
   * Hiding the row locally keeps every already-loaded page, and the scroll position, exactly where
   * they were.
   */
  private readonly deletedAssetIds = linkedSignal<unknown, Set<number>>({
    // Cleared whenever the criteria change: that re-queries from page 1, so nothing hidden under the old
    // filter can still be on screen. Purely a visual overlay — the header's total comes off the server
    // untouched, because any subtraction here goes wrong the moment a response arrives whose own
    // `totalCount` already excludes these rows.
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
    // "Generate stunning visuals…" is addressed to a jeweler about to render. A curator cannot render
    // at all — the create route bounces them — so they get a line about what this page is for them.
    const base = this.isSuperAdmin()
      ? this.t('aiStudio.library.platformSubtitle')
      : this.t('aiStudio.subtitle');
    // The server's count, untouched by the locally-hidden ids below: every response already
    // excludes them, so subtracting here would double-count the moment the next page lands.
    const total = this.library.totalCount();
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
    this.library
      .withPageSize(PAGE_SIZE)
      .withInfiniteScroll()
      .connectSource({
        criteria: this.criteria,
        debounceMs: 200,
        clear: () => this.criteria.set(AiStudioLibrary.filterDefaults()),
        params: (f, page): GetLibraryParams => ({
          ...page,
          TenantId: f.tenantId,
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
  }

  protected isFavorite(asset: AiStudioLibraryItemDto): boolean {
    return this.favorites.isFavorite(asset.id, asset.isFavorite);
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
  /** In-flight 4K state: the tile marker, the page banner and the one-job-at-a-time guard, plus recovery of a
   *  job still running after a refresh. Reloading the grid on completion is what brings the new master into
   *  view — it lands at the top, so this is one of the few places where {@link TableState.reload} (which
   *  restarts accumulation at page 1) is the right call rather than a scroll-losing one. */
  protected readonly upscale = injectUpscaleTracker(() => this.library.reload());

  /**
   * Print/4K in place: pixel-upscales this exact variation to a print-grade master — never a regeneration,
   * so the approved image is preserved. Charges a flat credit, hence the confirm dialog. The job runs
   * server-side like any render; the tracker owns everything after the accept.
   */
  protected upscaleImage(asset: AiStudioLibraryItemDto): void {
    if (asset.isUpscale || this.upscale.running()) return;

    this.confirm.confirmAction(() => this.upscale.start(asset.id), {
      header: this.t('aiStudio.upscale.confirmTitle'),
      message: this.t('aiStudio.upscale.confirmMessage'),
      severity: 'info',
      acceptLabel: this.t('aiStudio.upscale.action'),
      acceptIcon: 'pi pi-expand',
      successMessage: this.t('aiStudio.upscale.queued'),
    });
  }

  protected toggleFavorite(asset: AiStudioLibraryItemDto): void {
    this.favorites.toggle(asset.id, asset.isFavorite);
  }

  /** Toggle the favorites-only filter — writes the model; the table re-queries from page 1.
   *  Turning it off clears the field rather than setting `false`, so the filter goes back to unset. */
  protected toggleFavoritesFilter(): void {
    this.criteria.update((c) => ({ ...c, favoritesOnly: c.favoritesOnly ? null : true }));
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
