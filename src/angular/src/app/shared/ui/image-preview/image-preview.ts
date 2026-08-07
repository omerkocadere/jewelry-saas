import { Component, input, signal } from '@angular/core';
import { Refresh } from '@primeicons/angular/refresh';
import { Replay } from '@primeicons/angular/replay';
import { SearchMinus } from '@primeicons/angular/search-minus';
import { SearchPlus } from '@primeicons/angular/search-plus';
import { Times } from '@primeicons/angular/times';
import { GalleryModule } from 'primeng/gallery';

/**
 * Thumbnail that opens its full-size image in a fullscreen viewer.
 *
 * Replaces `p-image`, which v22 deprecated in favour of Gallery (`primeng-image.mjs`:
 * `@deprecated Use Gallery component instead`). Gallery is a compound API — PrimeNG's own
 * single-image demo is forty lines of markup — so the assembly lives here once rather than at each
 * of the seven call sites that used to be a single `<p-image>` tag.
 *
 * Gallery brings zoom and rotate, which `p-image`'s preview did not have; useful for inspecting
 * jewellery photos.
 *
 * **No `pGalleryDownload` button.** Gallery downloads by setting `download` on an anchor
 * (`primeng-gallery.mjs`), and browsers ignore that attribute cross-origin — our images are served
 * from CloudFront, so the anchor's `target="_blank"` took over and it merely opened a tab. Fetching
 * the bytes to save them ourselves fails too: CloudFront sends no CORS headers, so `fetch` throws.
 * A working download needs a same-origin backend endpoint that streams the object with
 * `Content-Disposition: attachment`, the way the Excel exports already do.
 */
@Component({
  selector: 'app-image-preview',
  imports: [GalleryModule, Replay, Refresh, SearchPlus, SearchMinus, Times],
  template: `
    <button
      type="button"
      class="block cursor-pointer transition-opacity hover:opacity-75"
      [class]="triggerClass()"
      [attr.aria-label]="alt()"
      (click)="open.set(true)"
    >
      <img [src]="src()" [alt]="alt()" [class]="imageClass()" [attr.loading]="loading()" />
    </button>

    @if (open()) {
      <p-gallery [fullscreen]="true" (onFullscreenChange)="open.set($event)">
        <p-gallery-backdrop />
        <p-gallery-header class="justify-end gap-0.5">
          <button pGalleryRotateLeft><svg data-p-icon="replay"></svg></button>
          <button pGalleryRotateRight><svg data-p-icon="refresh"></svg></button>
          <button pGalleryZoomIn><svg data-p-icon="search-plus"></svg></button>
          <button pGalleryZoomOut><svg data-p-icon="search-minus"></svg></button>
          <button class="p-gallery-action" (click)="open.set(false)">
            <svg data-p-icon="times"></svg>
          </button>
        </p-gallery-header>
        <p-gallery-content>
          <p-gallery-item>
            <img [src]="previewSrc() || src()" [alt]="alt()" />
          </p-gallery-item>
        </p-gallery-content>
      </p-gallery>
    }
  `,
})
export class ImagePreview {
  /** Thumbnail source. */
  readonly src = input.required<string>();
  /** Full-size source for the viewer; falls back to `src` when the thumbnail is already full size. */
  readonly previewSrc = input<string | null>(null);

  /**
   * Names the thumbnail *and* the button around it. Required, because it defaulted to `''` and three
   * of six call sites then shipped `aria-label=""` — a button a screen reader announces as "button"
   * and nothing more. The product code is what the callers had, and what the grid view already used.
   */
  readonly alt = input.required<string>();
  /** Classes for the `<img>` itself — sizing and fit. */
  readonly imageClass = input('');
  /** Classes for the clickable wrapper — positioning within the parent tile. */
  readonly triggerClass = input('');
  readonly loading = input<'lazy' | 'eager' | null>(null);

  protected readonly open = signal(false);
}
