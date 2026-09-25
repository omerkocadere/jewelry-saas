import { Component, input, output } from '@angular/core';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';

/**
 * Presentational "which mode is active" banner — the shared shape behind the create page's recipe-reuse,
 * product-mode and iterate-edit banners (thumbnail-or-fallback-icon, title + subtitle, an exit button).
 * Fully dumb: the host resolves i18n strings and owns what "exit" means for that mode.
 */
@Component({
  selector: 'app-mode-banner',
  imports: [ButtonDirective, Skeleton],
  templateUrl: './mode-banner.html',
})
export class ModeBanner {
  readonly thumbUrl = input<string | null | undefined>(null);
  /** PrimeIcons class (e.g. `pi-sparkles`), shown when there's no thumbnail. */
  readonly fallbackIcon = input.required<string>();
  readonly title = input.required<string>();
  readonly subtitle = input.required<string>();
  /** While true, a skeleton replaces the subtitle (the product banner's label loads async). */
  readonly loading = input(false);
  /** Adds a pointer cursor + hover affordance to the thumbnail/title block and enables {@link activate}
   *  (the product banner opens a detail drawer on click; other modes leave this off). */
  readonly clickable = input(false);
  readonly activate = output<void>();
  readonly exitLabel = input.required<string>();
  readonly exit = output<void>();
}
