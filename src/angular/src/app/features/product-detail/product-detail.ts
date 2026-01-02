import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiException, Client, ProductDto } from '@core/api/api-client';
import { SessionStore } from '@core/state';
import { ProductFormDialog } from '@features/products/product-form-dialog/product-form-dialog';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { GalleriaModule } from 'primeng/galleria';
import { ImageModule } from 'primeng/image';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-product-detail',
  templateUrl: './product-detail.html',
  styleUrls: ['./product-detail.css'],
  imports: [
    SkeletonModule,
    ImageModule,
    MessageModule,
    ProductFormDialog,
    GalleriaModule,
    CardModule,
    ButtonModule,
    RouterLink,
  ],
})
export class ProductDetail implements OnInit {
  // Input properties for modal mode
  shortCode = input<string | null>(null);
  isModal = input<boolean>(false);

  private readonly client = inject(Client);
  readonly session = inject(SessionStore);
  readonly Math = Math;

  productDetails = computed(() => {
    const p = this.product();
    const pipe = new DecimalPipe('tr-TR');

    if (!p) return [];

    const details = [
      { label: 'Kategori', value: p.categoryName },
      { label: 'Ürün Kodu', value: p.code },
      { label: 'Ayar', value: p.purity },
      { label: 'Kur', value: `${pipe.transform(p.exchangeRate, '1.2-2')} ₺` },
      { label: 'Ağırlık', value: `${pipe.transform(p.weightInGrams, '1.3-3')} gr` },
      {
        label: 'Has',
        value: p.pureWeight ? `${pipe.transform(p.pureWeight, '1.3-3')} gr` : '',
      },
    ];

    return details;
  });

  // Signals
  readonly product = signal<ProductDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly error = signal<string | null>(null);
  readonly dialogVisible = signal(false);
  readonly editProductId = signal<number | null>(null);

  // Derived State (Computed)
  readonly showAdminFeatures = computed(() => this.product()?.isOwner && this.session.isAdmin());
  readonly isDraft = computed(() => this.product()?.state === 'Draft');
  readonly images = computed(() => this.product()?.images ?? []);

  ngOnInit() {
    if (this.shortCode()) {
      this.loadProduct(this.shortCode()!);
    }
  }

  private loadProduct(shortCode: string): void {
    this.loading.set(true);

    this.client
      .getProductByShortCode(shortCode)
      .pipe(finalize(() => this.loading.set(false)))
      .subscribe({
        next: (product) => {
          this.product.set(product);
        },
        error: (err: ApiException) => {
          this.error.set('Ürün yüklenirken bir hata oluştu.');
          console.error('Failed to load product:', err);
        },
      });
  }

  openEditDialog(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.editProductId.set(productId);
    this.dialogVisible.set(true);
  }

  onProductSaved(): void {
    this.dialogVisible.set(false);
    if (this.shortCode()) {
      this.loadProduct(this.shortCode()!);
    }
  }
}
