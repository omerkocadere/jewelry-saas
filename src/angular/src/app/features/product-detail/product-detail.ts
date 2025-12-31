import { CommonModule } from '@angular/common';
import { Component, HostListener, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { Button } from 'primeng/button';
import { ImageModule } from 'primeng/image';
import { Skeleton } from 'primeng/skeleton';
import { ApiException, Client, ProductDto } from '../../core/api/api-client';
import { DecorativeLine } from '../../shared/components/decorative-line/decorative-line';

@Component({
  selector: 'app-product-detail',
  standalone: true,
  imports: [CommonModule, Skeleton, Button, ImageModule, DecorativeLine],
  templateUrl: './product-detail.html',
  styleUrls: ['./product-detail.css'],
})
export class ProductDetail implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly client = inject(Client);

  readonly product = signal<ProductDto | null>(null);
  readonly loading = signal<boolean>(true);
  readonly error = signal<string | null>(null);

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
}
