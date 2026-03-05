import { CommonModule } from '@angular/common';
import { Component, computed, inject, input, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { DisplayCurrency, ProductsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { KARAT_OPTIONS } from '@features/products/product-list/product-helpers';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { GalleriaModule } from 'primeng/galleria';
import { ImageModule } from 'primeng/image';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { AppCurrencyPipe } from '@shared/pipes/app-currency.pipe';
import { DialogHeaderComponent } from '@shared/ui';

/**
 * Product view states for state machine pattern
 * - loading: Loading skeleton
 * - error: Error message
 * - draft-editable: Draft product with admin edit capabilities
 * - draft-readonly: Draft product, read-only (guest/non-owner)
 * - active: Published product view
 */
type ProductViewState = 'loading' | 'error' | 'draft-editable' | 'draft-readonly' | 'active';

/** Typed detail item — template pipes handle all presentation formatting. */
interface DetailItem {
  label: string;
  value: string | number | null;
  type: 'text' | 'currency' | 'weight' | 'pure-gold';
  currencyCode?: DisplayCurrency;
}

@Component({
  selector: 'app-product-detail',
  templateUrl: './product-detail.html',
  styleUrls: ['./product-detail.css'],
  imports: [
    AppCurrencyPipe,
    CommonModule,
    SkeletonModule,
    ImageModule,
    MessageModule,
    ProductFormDialog,
    GalleriaModule,
    CardModule,
    ButtonModule,
    RouterLink,
    DialogModule,
    DialogHeaderComponent,
  ],
})
export class ProductDetail {
  // Input properties for modal mode
  shortCode = input<string | null>(null);
  isModal = input<boolean>(false);
  visible = model<boolean>(false); // Two-way binding for modal visibility

  private readonly client = inject(ProductsClient);
  readonly session = inject(SessionStore);
  readonly Math = Math;
  protected readonly t = injectT();

  // rxResource for async product data loading (Angular v21 best practice)
  // Automatically manages loading state, error handling, and reactivity
  private readonly productResource = rxResource({
    params: () => ({ code: this.shortCode() }),
    stream: ({ params }) => {
      // Only fetch if shortCode is valid
      if (!params.code || params.code.length === 0) {
        throw new Error(this.t('productDetail.invalidCode'));
      }
      return this.client.getProductByShortCode(params.code);
    },
  });

  // Exposed reactive state from resource
  readonly product = computed(() => this.productResource.value() ?? null);
  readonly loading = computed(() => this.productResource.isLoading());
  readonly error = computed(() => this.productResource.error()?.message ?? null);

  // Dialog state
  readonly dialogVisible = signal(false);
  readonly editProductId = signal<number | null>(null);

  // Product details computation
  productDetails = computed<DetailItem[]>(() => {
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

    // Sadece ürün sahibi admin görsün (müşteri maliyet bilgisi görmemeli)
    if (this.showAdminFeatures() && p.cost) {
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
    if (this.loading()) return 'loading';
    if (this.error()) return 'error';
    if (!this.product()) return 'error';

    const isDraft = this.product()?.state === 'Draft';
    const isOwner = this.product()?.isOwner;
    const isAdmin = this.session.isTenantAdmin();

    if (isDraft) {
      return isOwner && isAdmin ? 'draft-editable' : 'draft-readonly';
    }

    return 'active';
  });

  // Derived State (Computed)
  readonly showAdminFeatures = computed(
    () => this.product()?.isOwner && this.session.isTenantAdmin(),
  );
  readonly isDraft = computed(() => this.product()?.state === 'Draft');
  readonly images = computed(() => this.product()?.images ?? []);

  /**
   * Public method to reload product data
   * Call this from parent component after product updates
   */
  reloadProduct(): void {
    this.productResource.reload();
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
