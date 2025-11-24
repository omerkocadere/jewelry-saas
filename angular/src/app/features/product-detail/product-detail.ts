import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { CommonModule } from '@angular/common';
import { Client, ProductDto, ApiException } from '../../core/api/api-client';
import { ProgressSpinner } from 'primeng/progressspinner';
import { Button } from 'primeng/button';
import { catchError, of } from 'rxjs';
import { ImageModule } from 'primeng/image';

@Component({
  selector: 'app-product-detail',
  standalone: true,
  imports: [CommonModule, ProgressSpinner, Button, ImageModule],
  templateUrl: './product-detail.html',
  styleUrls: ['./product-detail.css'],
})
export class ProductDetail implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly client = inject(Client);

  product = signal<ProductDto | null>(null);
  loading = signal<boolean>(true);
  error = signal<string | null>(null);

  ngOnInit() {
    const shortCode = this.route.snapshot.queryParamMap.get('sc');

    if (!shortCode) {
      this.error.set('Ürün kodu bulunamadı');
      this.loading.set(false);
      return;
    }

    this.loadProduct(shortCode);
  }

  private loadProduct(shortCode: string) {
    this.loading.set(true);
    this.error.set(null);

    this.client
      .getProductByShortCode(shortCode)
      .pipe(
        catchError((err: ApiException) => {
          if (err.status === 404) {
            this.error.set('Ürün bulunamadı');
          } else {
            this.error.set('Bir hata oluştu. Lütfen tekrar deneyin.');
          }
          this.loading.set(false);
          return of(null);
        })
      )
      .subscribe({
        next: (product) => {
          if (product) {
            this.product.set(product);
          }
          this.loading.set(false);
        },
      });
  }

  goBack() {
    this.router.navigate(['/']);
  }

  getImageSrc(base64: string | undefined): string {
    if (!base64) {
      return 'assets/placeholder-jewelry.jpg';
    }
    return `data:image/jpeg;base64,${base64}`;
  }

  formatPrice(price: number): string {
    return new Intl.NumberFormat('tr-TR', {
      style: 'currency',
      currency: 'TRY',
    }).format(price);
  }

  formatWeight(weight: number): string {
    return `${weight.toFixed(3)} gr`;
  }
}
