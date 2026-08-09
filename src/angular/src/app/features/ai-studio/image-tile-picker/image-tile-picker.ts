import { Component, input, model } from '@angular/core';
import type { ProductImageDto } from '@core/api/models';
import { injectT } from '@core/i18n';

/**
 * Presentational "pick one image from a product's gallery" tile grid — the shared shape behind the product-mode
 * source picker and the replace-target picker (both: a grid of gallery photos, one selectable via a ring +
 * checkmark badge). The selected id is a two-way `model`; the host owns the data and the meaning of "selected".
 */
@Component({
  selector: 'app-image-tile-picker',
  templateUrl: './image-tile-picker.html',
})
export class ImageTilePicker {
  readonly images = input.required<ProductImageDto[]>();
  readonly selectedId = model<number | null>(null);
  /** Grid density — the two current call sites use 5 (top-strip source picker) or 3 (replace dialog). */
  readonly columns = input<3 | 5>(5);
  readonly disabled = input(false);
  /** Badges the gallery's primary (displayOrder === 1) photo — only the replace dialog needs this context. */
  readonly showPrimaryBadge = input(false);
  protected readonly t = injectT();

  protected select(image: ProductImageDto): void {
    this.selectedId.set(image.id);
  }
}
