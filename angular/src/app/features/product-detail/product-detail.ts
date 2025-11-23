import { Component, inject, signal, computed, OnInit } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { CommonModule } from '@angular/common';
import { Client, ProductDto, ApiException } from '../../core/api/api-client';
import { CardModule } from 'primeng/card';
import { SkeletonModule } from 'primeng/skeleton';
import { MessageModule } from 'primeng/message';
import { DividerModule } from 'primeng/divider';
import { TagModule } from 'primeng/tag';

@Component({
  selector: 'app-product-detail',
  imports: [CommonModule, CardModule, SkeletonModule, MessageModule, DividerModule, TagModule],
  templateUrl: './product-detail.html',
  styleUrl: './product-detail.css',
})
export class ProductDetail implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly apiClient = inject(Client);

  // Signals for reactive state
  protected product = signal<ProductDto | null>(null);
  protected loading = signal<boolean>(true);
  protected error = signal<string | null>(null);

  // Computed for image URL with fallback
  protected imageUrl = computed(() => {
    const prod = this.product();
    if (prod?.fotografBase64) {
      return `data:image/jpeg;base64,${prod.fotografBase64}`;
    }
    return 'https://placehold.co/600x800/e5e7eb/64748b?text=No+Image';
  });

  ngOnInit(): void {
    // Read 'sc' query parameter and fetch product
    this.route.queryParams.subscribe((params) => {
      const shortCode = params['sc'];
      if (shortCode) {
        this.fetchProduct(shortCode);
      } else {
        this.error.set('No product code provided. Please add ?sc=CODE to the URL.');
        this.loading.set(false);
      }
    });
  }

  private fetchProduct(shortCode: string): void {
    this.loading.set(true);
    this.error.set(null);

    this.apiClient.getProductByShortCode(shortCode).subscribe({
      next: (product) => {
        this.product.set(product);
        this.loading.set(false);
      },
      error: (err: ApiException) => {
        if (err.status === 404) {
          this.error.set('Product not found. Please check the product code.');
        } else {
          this.error.set('Failed to load product details. Please try again later.');
        }
        this.loading.set(false);
        console.error('API Error:', err);
      },
    });
  }
}
