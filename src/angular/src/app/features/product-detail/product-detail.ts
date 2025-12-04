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

  /** Demo mode - determined by route data, uses public endpoint (TenantId=1) */
  readonly isDemoMode = signal<boolean>(false);

  /** Demo product short codes for navigation */
  readonly demoShortCodes = ['1', '2', '3', '4', '5'];

  /** Current short code */
  readonly currentShortCode = signal<string>('');

  /** Current index in demo products (0-based) */
  readonly currentIndex = computed(() =>
    Math.max(0, this.demoShortCodes.indexOf(this.currentShortCode()))
  );

  /** Can navigate to previous */
  readonly canGoPrev = computed(() => this.currentIndex() > 0);

  /** Can navigate to next */
  readonly canGoNext = computed(() => this.currentIndex() < this.demoShortCodes.length - 1);

  /** Keyboard navigation for demo mode */
  @HostListener('window:keydown', ['$event'])
  handleKeyboard(event: KeyboardEvent) {
    if (!this.isDemoMode() || this.loading()) return;

    if (event.key === 'ArrowLeft') {
      this.goPrev();
    } else if (event.key === 'ArrowRight') {
      this.goNext();
    }
  }

  ngOnInit() {
    // Check if this is demo mode from route data
    this.isDemoMode.set(this.route.snapshot.data['demo'] === true);

    const shortCode = this.route.snapshot.queryParamMap.get('sc');

    if (!shortCode) {
      this.error.set('Ürün kodu bulunamadı');
      this.loading.set(false);
      return;
    }

    this.currentShortCode.set(shortCode);
    this.loadProduct(shortCode);
  }

  private loadProduct(shortCode: string): void {
    this.loading.set(true);
    this.error.set(null);

    // Choose endpoint based on mode:
    // - Demo: Public endpoint, TenantId=1, no auth required
    // - Normal: Auth required, user's tenant
    const request$ = this.isDemoMode()
      ? this.client.getDemoProductByShortCode(shortCode)
      : this.client.getProductByShortCode(shortCode);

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

  /** Navigate to previous demo product */
  goPrev(): void {
    if (!this.canGoPrev()) return;
    const currentIdx = this.demoShortCodes.indexOf(this.currentShortCode());
    if (currentIdx > 0) {
      this.navigateToProduct(this.demoShortCodes[currentIdx - 1]);
    }
  }

  /** Navigate to next demo product */
  goNext(): void {
    if (!this.canGoNext()) return;
    const currentIdx = this.demoShortCodes.indexOf(this.currentShortCode());
    if (currentIdx < this.demoShortCodes.length - 1) {
      this.navigateToProduct(this.demoShortCodes[currentIdx + 1]);
    }
  }

  /** Navigate to a specific demo product */
  navigateToProduct(shortCode: string): void {
    this.currentShortCode.set(shortCode);
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { sc: shortCode },
      queryParamsHandling: 'merge',
    });
    this.loadProduct(shortCode);
  }
}
