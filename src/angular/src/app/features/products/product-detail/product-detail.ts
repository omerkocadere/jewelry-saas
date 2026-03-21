import { Location, NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, model, output, signal } from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { DisplayCurrency, ProductsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { BarcodeScannerService } from '@core/services/barcode-scanner.service';
import { ThemeService } from '@core/services/theme.service';
import { SessionStore } from '@core/state';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { KARAT_OPTIONS, getKaratFineness } from '@features/products/product-list/product-helpers';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { ButtonModule } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';
import { GalleriaModule } from 'primeng/galleria';
import { SkeletonModule } from 'primeng/skeleton';
import { throwError } from 'rxjs';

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
  type: 'text' | 'currency' | 'weight' | 'pure-gold';
  label: string;
  value: string | number | null;
  currencyCode?: DisplayCurrency;
}

@Component({
  selector: 'app-product-detail',
  templateUrl: './product-detail.html',
  styleUrl: './product-detail.css',
  imports: [
    NgTemplateOutlet,
    AppCurrencyPipe,
    SkeletonModule,
    ProductFormDialog,
    GalleriaModule,
    ButtonModule,
    DrawerModule,
  ],
})
export class ProductDetail {
  shortCode = input<string | null>(null);
  // Two-way binding: when embedded, parent controls visibility.
  // withComponentInputBinding passes undefined (not the model default) in the routed context;
  // visibleResolved normalises that so templates stay clean.
  visible = model<boolean>(true);
  /** Resolved visibility — accounts for withComponentInputBinding passing undefined
   *  instead of the model's default (true) in the routed page context. */
  readonly visibleResolved = computed(() => this.visible() !== false);
  /** Pass true from parent components (kiosk, product-list) to render as a PrimeNG Drawer.
   *  Omit or pass false (default) for the standalone /product/:shortCode route — renders
   *  as a full page with no modal backdrop. */
  drawerMode = input<boolean>(false);
  productSaved = output<void>();

  private readonly barcodeScanner = inject(BarcodeScannerService);
  private readonly client = inject(ProductsClient);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);

  // In page mode the QR scanner can override the route's short-code without re-routing.
  private readonly scannedCode = signal<string | null>(null);
  private readonly effectiveShortCode = computed(() => this.scannedCode() ?? this.shortCode());
  protected readonly t = injectT();
  protected readonly themeService = inject(ThemeService);

  // rxResource for async product data loading (Angular v21 best practice)
  // Automatically manages loading state, error handling, and reactivity
  private readonly productResource = rxResource({
    params: () => ({ code: this.effectiveShortCode() }),
    stream: ({ params }) => {
      // Only fetch if shortCode is valid
      if (!params.code) {
        return throwError(() => new Error(this.t('productDetail.invalidCode')));
      }
      return this.client.getByShortCode(params.code);
    },
  });

  // Exposed reactive state from resource
  readonly product = computed(() =>
    this.productResource.hasValue() ? this.productResource.value() : null,
  );
  readonly loading = computed(() => this.productResource.isLoading());
  // Always reflect the latest error — including after a failed reload where hasValue() may still be true.
  readonly error = computed(() => this.productResource.error()?.message ?? null);

  // Dialog state
  readonly createOrEditDialogVisible = signal(false);
  readonly editProductId = signal<number | null>(null);

  // Product details computation
  readonly productDetails = computed<DetailItem[]>(() => {
    const p = this.product();
    if (!p) return [];

    const karatLabel = KARAT_OPTIONS.find((k) => k.value === p.purity)?.label ?? `${p.purity}`;

    const details: DetailItem[] = [
      { type: 'text', label: this.t('productDetail.category'), value: p.categoryName },
      { type: 'text', label: this.t('productDetail.productCode'), value: p.code },
      { type: 'text', label: this.t('productDetail.purity'), value: karatLabel },
      {
        type: 'currency',
        label: this.t('productDetail.exchangeRate'),
        value: p.goldRateDisplay ?? null,
        currencyCode: p.currencyCode,
      },
      { type: 'weight', label: this.t('productDetail.weight'), value: p.grossWeight },
      { type: 'weight', label: this.t('productDetail.netWeight'), value: p.netWeight },
    ];

    // Show pure gold content only to the product owner admin; do not expose raw material data to customers
    if (this.showAdminFeatures()) {
      details.push({
        type: 'pure-gold',
        label: this.t('productDetail.fineGoldWeight'),
        value: getKaratFineness(p.purity) * p.netWeight,
      });
    }

    return details;
  });

  // State Machine - Computed Signal (Reactive)
  readonly viewState = computed<ProductViewState>(() => {
    // Only show skeleton on initial load — preserve existing product during background reload.
    if (this.loading() && !this.product()) return 'loading';
    if (this.error()) return 'error';
    const p = this.product();
    if (!p) return 'error';

    if (p.state === 'Draft') {
      return !!p.isOwner && this.session.isTenantAdmin() ? 'draft-editable' : 'draft-readonly';
    }

    return 'active';
  });

  // Derived State (Computed)
  readonly showAdminFeatures = computed(
    () => !!this.product()?.isOwner && this.session.isTenantAdmin(),
  );
  readonly isDraft = computed(() => this.product()?.state === 'Draft');
  readonly images = computed(() => this.product()?.images ?? []);

  // Always equal to images count so PrimeNG never enables the scroll pager.
  readonly galleriaNumVisible = computed(() => this.images().length);
  readonly galleriaPassThrough = computed(() => ({
    root: {
      class: 'w-full rounded-2xl overflow-hidden border border-neutral-200 dark:border-white/10',
    },
    thumbnails: { class: 'bg-neutral-50 dark:bg-neutral-950' },
    thumbnailContent: { class: 'bg-neutral-50 dark:bg-neutral-950 pt-2' },
    thumbnailItems: { class: 'flex justify-center w-full gap-10' },
    thumbnailItem: { style: 'flex: none' },
    prevButton: {
      class:
        'text-primary-400/80 bg-neutral-900/20 dark:bg-black/40 hover:bg-neutral-900/30 dark:hover:bg-black/60 hover:text-primary-400',
    },
    nextButton: {
      class:
        'text-primary-400/80 bg-neutral-900/20 dark:bg-black/40 hover:bg-neutral-900/30 dark:hover:bg-black/60 hover:text-primary-400',
    },
  }));

  // Responsive options also keep numVisible === images.length so scroll is never triggered.
  readonly galleriaResponsiveOptions = computed(() => [
    { breakpoint: '1024px', numVisible: this.images().length },
    { breakpoint: '768px', numVisible: this.images().length },
  ]);

  constructor() {
    // Passively listen for barcode scanner input (HID keyboard: rapid single-char
    // keydowns terminated by Enter). The active guard disables processing in drawer
    // mode so embedded uses are not affected by scanner events.
    this.barcodeScanner
      .scans$(
        false,
        computed(() => !this.drawerMode() && !this.createOrEditDialogVisible()),
      )
      .pipe(takeUntilDestroyed())
      .subscribe((code) => {
        this.scannedCode.set(code);
        this.location.replaceState('/product/' + code);
      });
  }

  /**
   * Public method to reload product data
   * Call this from parent component after product updates
   */
  reloadProduct(): void {
    this.productResource.reload();
  }

  /**
   * Closes the drawer. When used as a standalone route (e.g. /product/:shortCode),
   * also navigates back in browser history so the user is not left on a blank page.
   */
  /**
   * Closes the drawer by setting visible to false.
   * hide() alone doesn't emit visibleChange, causing Angular to re-open the drawer.
   * Backdrop animation is disabled via CSS so this is instant.
   */
  close(): void {
    this.navigateOnClose();
  }

  onDrawerHide(): void {
    // Fires when PrimeNG closes internally (Escape key, backdrop click).
    this.navigateOnClose();
  }

  private navigateOnClose(): void {
    if (!this.drawerMode()) {
      // Page mode: navigate back if there is SPA history, otherwise go home.
      if (globalThis.history.length > 1) {
        this.location.back();
      } else {
        this.router.navigate(['/home']);
      }
    } else {
      // Drawer mode: just hide — parent component controls the URL.
      this.visible.set(false);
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

  onProductSaved(): void {
    this.createOrEditDialogVisible.set(false);
    // Reload product data after save
    this.productResource.reload();
    // Notify parent (e.g. product-list) so it can reload the table too
    this.productSaved.emit();
  }
}
