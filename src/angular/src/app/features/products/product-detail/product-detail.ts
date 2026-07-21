import { DatePipe, Location, NgOptimizedImage, NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  effect,
  HostListener,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DisplayCurrency, ProductDto, ProductsClient } from '@core/api/api-client';
import { BarcodeScanner } from '@core/hardware';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ThemeManager } from '@core/ui';
import { MarkAsSoldDialog } from '@features/products/mark-as-sold-dialog/mark-as-sold-dialog';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { getKaratFineness, getKaratLabel } from '@features/products/product-list/product-helpers';
import { WhatsappButton } from '@shared/components/whatsapp-button/whatsapp-button';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { GramPipe } from '@shared/pipes/gram.pipe';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { GalleriaModule } from 'primeng/galleria';
import { SkeletonModule } from 'primeng/skeleton';
import { TooltipModule } from 'primeng/tooltip';
import { EMPTY, filter } from 'rxjs';

/**
 * Product view states for state machine pattern
 * - loading: Loading skeleton
 * - error: Error message
 * - draft-editable: Draft product with admin edit capabilities
 * - draft-readonly: Draft product, read-only (guest/non-owner)
 * - active: Published product view
 */
type ProductViewState = 'loading' | 'error' | 'draft-editable' | 'draft-readonly' | 'active';

interface DetailItem {
  type: 'text' | 'currency' | 'weight' | 'pure-metal';
  label: string;
  value: string | number | null;
  currencyCode?: DisplayCurrency;
  provider?: string | null;
}

@Component({
  selector: 'app-product-detail',
  templateUrl: './product-detail.html',
  styleUrl: './product-detail.css',
  imports: [
    NgTemplateOutlet,
    DatePipe,
    AppCurrencyPipe,
    GramPipe,
    SkeletonModule,
    ProductFormDialog,
    MarkAsSoldDialog,
    GalleriaModule,
    NgOptimizedImage,
    ButtonModule,
    DrawerModule,
    TooltipModule,
    WhatsappButton,
  ],
})
export class ProductDetail {
  /**
   * Product code supplied by the parent or the Angular router.
   *   - Drawer mode: product-list / kiosk updates this input when a product is selected.
   *   - Standalone: router binds the URL param :shortCode via withComponentInputBinding().
   *
   * input() returns InputSignal<T> — no .set() method exists. This component
   * NEVER writes to shortCode in any mode; TypeScript enforces this at compile time.
   */
  shortCode = input<string | null>(null);
  /** When set, bypasses scanProduct and loads the product via the authenticated getProductById endpoint. */
  productId = input<number | null>(null);
  /** Optional pre-loaded product from a parent that already fetched it (AI Studio holds it for its banner +
   *  source picker). When set, the initial view shows it directly instead of repeating the same getProductById
   *  the parent just made; any reload (edit / mark-sold / rescan) clears it and re-fetches fresh via productId,
   *  so stale data never lingers. Callers that omit it fetch exactly as before. */
  productSeed = input<ProductDto | null>(null);
  visible = model<boolean>(true);
  drawerMode = input<boolean>(false);
  productSaved = output<void>();

  private readonly client = inject(ProductsClient);
  private readonly confirmationHelper = inject(ConfirmDialogHelper);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  private readonly barcodeScanner = inject(BarcodeScanner);
  protected readonly t = injectT();
  protected readonly theme = inject(ThemeManager);

  /**
   * Writable copy of shortCode via linkedSignal — drives the API call.
   * Auto-syncs when shortCode changes (set by parent / router), but this component
   * can also write to it directly.
   *
   * Why not use shortCode directly? InputSignal<T> has no .set() — it can't be written.
   * Drawer mode: parent sets shortCode → currentCode syncs → resource re-fetches.
   * Standalone: barcode scan → currentCode.set(code). shortCode stays as the original URL value.
   */
  private readonly currentCode = linkedSignal(() => this.shortCode());

  /** Writable copy of {@link productSeed}: any reload clears it so the id-backed resource takes over with
   *  fresh data (while a seed is present the resource stays idle, avoiding the duplicate initial fetch). */
  private readonly seed = linkedSignal(() => this.productSeed());

  /**
   * Fetches product data. Re-fetches automatically when currentCode changes.
   * Returns EMPTY (stays idle) when there is no code yet — previously throwError
   * was used here, which put the resource into an error state before any scan.
   */
  private readonly productResource = rxResource({
    // A parent-supplied seed backs the initial view; stay idle (no duplicate fetch) until a reload clears it.
    params: () => (this.seed() ? undefined : { code: this.currentCode(), id: this.productId() }),
    stream: ({ params }) => {
      if (params.id) return this.client.getProductById(params.id);
      if (params.code) return this.client.scanProduct(params.code);
      return EMPTY;
    },
  });

  constructor() {
    // filter(() => !this.drawerMode()): in drawer mode the parent (product-list/kiosk)
    // already subscribes to scans and updates shortCode. If this component also listened,
    // it would cause duplicate API calls and compete with the parent for state ownership.
    // In standalone mode (/product/:shortCode) there is no parent, so this component owns scanning.
    this.barcodeScanner
      .scans$()
      .pipe(
        filter(() => !this.drawerMode()),
        takeUntilDestroyed(),
      )
      .subscribe((code) => {
        if (this.currentCode() === code) {
          // Same product rescanned — code didn't change so the resource won't
          // auto-refetch. Force a reload to get updated exchange rates.
          this.refetch();
        } else {
          // Different product scanned — update the code and the resource
          // will automatically fetch the new product.
          this.currentCode.set(code);
        }
      });

    // Kiosk subscribes with intercept:true, calling preventDefault on every keystroke at capture
    // phase — form inputs in the edit dialog would never receive characters. Pause the scanner
    // while the dialog is open; resume on close (or on destroy if the component is torn down
    // while the dialog is still open).
    effect((onCleanup) => {
      // Pause whenever ANY dialog that requires keyboard input is open.
      // Both the create/edit dialog and the mark-as-sold dialog have text fields;
      // in kiosk mode (intercept:true) every keystroke is captured at the document
      // level and would never reach the form inputs unless the scanner is paused.
      const shouldPause = this.createOrEditDialogVisible() || this.markAsSoldDialogVisible();
      if (shouldPause) {
        this.barcodeScanner.pause();
        onCleanup(() => this.barcodeScanner.resume());
      }
    });
  }

  // Exposed reactive state from resource. Prefer the parent-supplied seed (already fetched); the resource
  // backs the fetch paths (scan, id, or a post-edit reload once the seed is cleared).
  readonly product = computed(
    () => this.seed() ?? (this.productResource.hasValue() ? this.productResource.value() : null),
  );
  readonly loading = computed(() => this.productResource.isLoading());
  // Always reflect the latest error — including after a failed reload where hasValue() may still be true.
  readonly error = computed(() => this.productResource.error()?.message ?? null);

  // Dialog state
  readonly createOrEditDialogVisible = signal(false);
  readonly editProductId = signal<number | null>(null);
  readonly markAsSoldDialogVisible = signal(false);

  // Product details computation
  readonly productDetails = computed<DetailItem[]>(() => {
    const p = this.product();
    if (!p) return [];

    const details: DetailItem[] = [
      { type: 'text', label: this.t('productDetail.category'), value: p.categoryName },
      { type: 'text', label: this.t('productDetail.productCode'), value: p.code },
    ];

    if (p.pricingMode !== 'FixedCost') {
      const karatLabel = getKaratLabel(p.purity);
      details.push(
        { type: 'text', label: this.t('productDetail.purity'), value: karatLabel },
        {
          type: 'currency',
          label: this.t('productDetail.exchangeRate'),
          value: p.metalRateDisplay ?? null,
          currencyCode: p.currencyCode ?? undefined,
          provider: p.metalRateProvider ?? null,
        },
        { type: 'weight', label: this.t('productDetail.weight'), value: p.grossWeight ?? null },
        { type: 'weight', label: this.t('productDetail.netWeight'), value: p.netWeight ?? null },
      );

      // Show pure gold content only to the product owner admin; do not expose raw material data to customers
      if (this.showAdminFeatures() && p.purity != null && p.netWeight != null) {
        details.push({
          type: 'pure-metal',
          label:
            p.metalType === 'Gold'
              ? this.t('productDetail.fineGoldWeight')
              : this.t('productDetail.fineSilverWeight'),
          value: getKaratFineness(p.purity) * p.netWeight,
        });
      }
    }

    // Measurement (ring size, necklace length, etc.) — shown for any pricingMode when category has a measurement type
    if (p.measurementValue != null && p.categoryMeasurementType !== 'None') {
      const measurementLabel = (() => {
        switch (p.categoryMeasurementType) {
          case 'Size':
            return this.t('productForm.measurementSize');
          case 'Length':
            return this.t('productForm.measurementLength');
          case 'Width':
            return this.t('productForm.measurementWidth');
          case 'Diameter':
            return this.t('productForm.measurementDiameter');
          default:
            return this.t('productDetail.measurementValue');
        }
      })();
      details.push({ type: 'text', label: measurementLabel, value: p.measurementValue });
    }

    return details;
  });

  // State Machine - Computed Signal (Reactive)
  readonly viewState = computed<ProductViewState>(() => {
    // No code yet — show the loading skeleton/placeholder. productResource returns EMPTY
    // (not throwError), so the resource itself stays in idle state; this guard prevents
    // viewState from falling through to 'error' before a product code is available.
    if (!this.currentCode() && !this.productId() && !this.seed()) return 'loading';
    // Only show skeleton on initial load — preserve existing product during background reload.
    if (this.loading() && !this.product()) return 'loading';
    if (this.error()) return 'error';
    const p = this.product();
    if (!p) return 'error';

    if (p.state === 'Draft') {
      return !!p.isOwner && this.session.canEditProduct(p.storeId)
        ? 'draft-editable'
        : 'draft-readonly';
    }

    return 'active';
  });

  // Derived State (Computed)
  readonly showAdminFeatures = computed(
    () => !!this.product()?.isOwner && this.session.canEditProduct(this.product()?.storeId),
  );

  /** Whether the current user can mark this product as sold / available. */
  readonly showMarkSoldFeatures = computed(
    () => !!this.product()?.isOwner && this.session.canMarkSold(this.product()?.storeId),
  );
  readonly showSaleInfo = computed(
    () => this.product()?.state === 'Sold' && this.session.isAnyAdmin(),
  );
  readonly isDraft = computed(() => this.product()?.state === 'Draft');
  readonly images = computed(() => this.product()?.images ?? []);

  // Always equal to images count so PrimeNG never enables the scroll pager.
  readonly galleriaNumVisible = computed(() => this.images().length);
  readonly galleriaPassThrough = {
    root: {
      class: 'w-full rounded-2xl overflow-hidden border-none',
    },
    thumbnails: { class: 'bg-transparent' },
    thumbnailContent: { class: 'bg-transparent pt-2' },
    thumbnailItems: { class: 'flex justify-center w-full gap-10' },
    thumbnailItem: { style: 'flex: none' },
    prevButton: {
      class:
        'text-surface-500 dark:text-white/60 bg-transparent hover:bg-surface-200/50 dark:hover:bg-white/10 hover:text-surface-900 dark:hover:text-white transition-all',
    },
    nextButton: {
      class:
        'text-surface-500 dark:text-white/60 bg-transparent hover:bg-surface-200/50 dark:hover:bg-white/10 hover:text-surface-900 dark:hover:text-white transition-all',
    },
  };

  // Responsive options also keep numVisible === images.length so scroll is never triggered.
  readonly galleriaResponsiveOptions = computed(() => [
    { breakpoint: '1024px', numVisible: this.images().length },
    { breakpoint: '768px', numVisible: this.images().length },
  ]);

  /**
   * Public method to reload product data
   * Call this from parent component after product updates
   */
  reloadProduct(): void {
    this.refetch();
  }

  /** Reload fresh from the server. Drops any parent-supplied seed first so the id-backed resource actually
   *  re-fetches — while a seed is present the resource is idle, so a bare reload() would be a no-op. */
  private refetch(): void {
    this.seed.set(null);
    this.productResource.reload();
  }

  close(): void {
    this.navigateOnClose();
  }

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.drawerMode() && !this.createOrEditDialogVisible() && !this.markAsSoldDialogVisible()) {
      this.navigateOnClose();
    }
  }

  onDrawerHide(): void {
    // Fires when PrimeNG closes internally (backdrop click).
    this.navigateOnClose();
  }

  private navigateOnClose(): void {
    if (this.drawerMode()) {
      // Drawer mode: just hide — parent component controls the URL.
      this.visible.set(false);
    } else if (globalThis.history.length > 1) {
      // Page mode: navigate back if there is SPA history, otherwise go home.
      this.location.back();
    } else {
      this.router.navigate(['/home']);
    }
  }

  goHome(): void {
    // Do NOT set visible=false before navigating. PrimeNG Drawer's onDestroy()
    // only calls destroyModal() — which removes the mask from document.body —
    // when this.visible === true at destroy time. Setting visible=false first
    // starts the leave-animation; the router then destroys the component before
    // animationend fires, so destroyModal() is never called and the backdrop is
    // permanently orphaned in the DOM.
    this.router.navigate(['/home']);
  }

  openEditDialog(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.editProductId.set(productId);
    this.createOrEditDialogVisible.set(true);
  }

  /** AI Studio product path: open the create page with this product's gallery as the source picker. */
  openAiStudio(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.router.navigate(['/ai-studio'], { queryParams: { productId } });
  }

  onProductSaved(): void {
    this.createOrEditDialogVisible.set(false);
    // Reload product data after save
    this.refetch();
    // Notify parent (e.g. product-list) so it can reload the table too
    this.productSaved.emit();
  }

  confirmMarkAsSold(): void {
    if (!this.product()) return;
    this.markAsSoldDialogVisible.set(true);
  }

  onMarkAsSoldSaved(): void {
    this.refetch();
    this.productSaved.emit();
  }

  confirmMarkAsAvailable(): void {
    const p = this.product();
    if (!p) return;

    this.confirmationHelper.confirmAction(() => this.client.markAsAvailable(p.id), {
      header: this.t('productDetail.markAsAvailable'),
      message: this.t('productDetail.confirmMarkAsAvailable'),
      severity: 'warn',
      acceptLabel: this.t('productDetail.markAsAvailable'),
      acceptIcon: 'pi pi-replay',
      acceptSeverity: 'warn',
      successMessage: this.t('productDetail.markAsAvailableSuccess'),
      messageHeader: this.t('productDetail.markAsAvailable'),
      onSuccess: () => {
        this.refetch();
        this.productSaved.emit();
      },
    });
  }
}
