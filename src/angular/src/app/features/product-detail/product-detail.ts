import { CommonModule } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Button } from 'primeng/button';
import { ImageModule } from 'primeng/image';
import { MessageModule } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';

import { ApiException, Client, ProductDto } from '@core/api/api-client';
import { SessionStore } from '@core/state';
import { DecorativeLine } from '@shared/components/decorative-line/decorative-line';

@Component({
  selector: 'app-product-detail',
  standalone: true,
  imports: [CommonModule, Skeleton, Button, ImageModule, MessageModule, DecorativeLine],
  templateUrl: './product-detail.html',
  styleUrls: ['./product-detail.css'],
})
export class ProductDetail implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly client = inject(Client);
  readonly session = inject(SessionStore);

  readonly product = signal<ProductDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly error = signal<string | null>(null);

  // Admin & Owner feature flags (computed from backend DTO and session)
  readonly isOwner = computed(() => this.product()?.isOwner ?? false);

  /**
   * Shows admin features when the current session user is an Admin or the owner of the product
   */
  readonly showAdminFeatures = computed(() => this.isOwner() || this.session.isAdmin());

  /**
   * Owner-specific warnings to display in the UI (empty for anonymous users)
   */
  readonly ownerWarnings = computed(() =>
    this.isOwner() ? this.product()?.accessWarnings ?? [] : []
  );

  ngOnInit() {
    // Get shortCode from query params
    const shortCode = this.route.snapshot.queryParamMap.get('sc');

    if (!shortCode) {
      this.error.set('Ürün kodu bulunamadı');
      this.loading.set(false);
      return;
    }

    this.loadProduct(shortCode);
  }

  private loadProduct(shortCode: string): void {
    this.loading.set(true);
    this.error.set(null);

    const request$ = this.client.getProductByShortCode(shortCode);

    request$.subscribe({
      next: (product) => {
        this.product.set(product);
        this.loading.set(false);
      },
      error: (err: ApiException) => {
        const detail = err.result?.detail || err.result?.title;
        this.error.set(detail || 'Bir hata oluştu');
        this.loading.set(false);
      },
    });
  }

  goBack(): void {
    this.router.navigate(['/']);
  }

  getImageSrc(base64: string | undefined): string {
    if (!base64) {
      return 'assets/placeholder-jewelry.jpg';
    }
    return `data:image/jpeg;base64,${base64}`;
  }

  formatPrice(price: number): string {
    const formatted = price.toLocaleString('tr-TR', {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2,
    });
    return `${formatted} ₺`;
  }

  formatWeight(weight: number): string {
    return `${weight.toFixed(3)} gr`;
  }

  /**
   * Opens the product edit flow by navigating to the product list with `?edit={id}`
   * The `product-list` component listens for this query param and opens the dialog.
   */
  openEditDialog(): void {
    const productId = this.product()?.id;
    if (!productId) return;

    this.router.navigate(['/products'], {
      queryParams: { edit: productId },
      replaceUrl: true,
    });
  }
}
