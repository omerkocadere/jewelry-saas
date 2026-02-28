import { Component, input, output } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonModule } from 'primeng/button';
import { BadgeModule } from 'primeng/badge';
import { OverlayBadgeModule } from 'primeng/overlaybadge';
import { TooltipModule } from 'primeng/tooltip';

@Component({
  selector: 'app-product-image-card',
  imports: [ButtonModule, BadgeModule, OverlayBadgeModule, TooltipModule],
  templateUrl: './product-image-card.html',
})
export class ProductImageCard {
  imageUrl = input.required<string>();
  displayName = input.required<string>();
  index = input.required<number>();
  fileSize = input<number>();

  remove = output<void>();
  protected readonly t = injectT();

  formatFileSize(bytes: number): string {
    if (bytes === 0) return '0 Bytes';
    const k = 1024;
    const sizes = ['Bytes', 'KB', 'MB'];
    const i = Math.floor(Math.log(bytes) / Math.log(k));
    return Math.round(bytes / Math.pow(k, i)) + ' ' + sizes[i];
  }
}
