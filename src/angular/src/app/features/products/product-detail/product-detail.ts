import { Location } from '@angular/common';
import { Component, computed, inject, input, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { DisplayCurrency, ProductsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { KARAT_OPTIONS } from '@features/products/product-list/product-helpers';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { ThemeService } from '@core/services/theme.service';
import { DrawerModule } from 'primeng/drawer';
import { ButtonModule } from 'primeng/button';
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
  // In routed context, withComponentInputBinding passes undefined (not the model default),
  // so the HTML uses '[visible]="visible() !== false"' to handle that case.
  visible = model<boolean>(true);

  private readonly client = inject(ProductsClient);
  private readonly activatedRoute = inject(ActivatedRoute);
  private readonly location = inject(Location);
  private readonly router = inject(Router);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();
  protected readonly themeService = inject(ThemeService);

  // rxResource for async product data loading (Angular v21 best practice)
  // Automatically manages loading state, error handling, and reactivity
  private readonly productResource = rxResource({
    params: () => ({ code: this.shortCode() }),
    stream: ({ params }) => {
      // Only fetch if shortCode is valid
      if (!params.code) {
        return throwError(() => new Error(this.t('productDetail.invalidCode')));
      }
      return this.client.getProductByShortCode(params.code);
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
  readonly dialogVisible = signal(false);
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
      { type: 'weight', label: this.t('productDetail.weight'), value: p.weightInGrams },
    ];

    // Show pure gold content only to the product owner admin; do not expose raw material data to customers
    if (this.showAdminFeatures() && p.cost != null) {
      details.push({
        type: 'pure-gold',
        label: this.t('productDetail.costPerGram'),
        value: p.cost * p.weightInGrams,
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

  // Stable passthrough config and numVisible — avoids new object allocation on each CD cycle.
  // Classes use Tailwind dark: variants so the galleria adapts to the active theme.
  readonly galleriaNumVisible = computed(() => Math.min(4, this.images().length));
  readonly galleriaPassThrough = computed(() => ({
    root: {
      class: 'w-full rounded-2xl overflow-hidden border border-neutral-200 dark:border-white/10',
    },
    thumbnails: { class: 'bg-neutral-50 dark:bg-neutral-950' },
    thumbnailContent: { class: 'bg-neutral-50 dark:bg-neutral-950 pt-2' },
    thumbnailItems: { class: this.images().length < 5 ? 'flex justify-center w-full' : '' },
    prevButton: {
      class:
        'text-primary-400/80 bg-neutral-900/20 dark:bg-black/40 hover:bg-neutral-900/30 dark:hover:bg-black/60 hover:text-primary-400',
    },
    nextButton: {
      class:
        'text-primary-400/80 bg-neutral-900/20 dark:bg-black/40 hover:bg-neutral-900/30 dark:hover:bg-black/60 hover:text-primary-400',
    },
  }));

  // Stable responsive options for galleria — avoids new array allocation on each CD cycle
  readonly galleriaResponsiveOptions = computed(() => [
    { breakpoint: '1024px', numVisible: Math.min(3, this.images().length) },
    { breakpoint: '768px', numVisible: Math.min(2, this.images().length) },
  ]);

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
    this.visible.set(false);
    this.navigateOnClose();
  }

  onDrawerHide(): void {
    // Fires when PrimeNG closes internally (Escape key, backdrop click).
    this.navigateOnClose();
  }

  private navigateOnClose(): void {
    // params['shortCode'] is set only when the component is activated as the
    // standalone '/product/:shortCode' route. In embedded (product list) mode
    // the parent route has no shortCode param so this is undefined.
    if (this.activatedRoute.snapshot.params['shortCode'] != null) {
      this.location.back();
    }
  }

  goHome(): void {
    this.visible.set(false);
    this.router.navigate(['/home']);
  }

  openEditDialog(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.editProductId.set(productId);
    this.dialogVisible.set(true);
  }

  onProductSaved(): void {
    this.dialogVisible.set(false);
    // Reload product data after save
    this.productResource.reload();
  }
}
