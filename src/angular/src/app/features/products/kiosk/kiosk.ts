import { NgOptimizedImage } from '@angular/common';
import { Component, DestroyRef, inject, isDevMode, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { injectScanner } from '@core/scanning';
import { BREAKPOINT, mediaQuerySignal } from '@core/utils/media-query.signal';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ButtonDirective } from 'primeng/button';

/** How long the scan flash stays lit. Purely cosmetic feedback that a code landed. */
const FLASH_MS = 800;

/**
 * Full-screen kiosk for in-store scanning.
 *
 * Both input modes — the HID reader and the camera — arrive through one `injectScanner`, so the
 * kiosk never sees which one produced a code.
 */
@Component({
  selector: 'app-kiosk',
  templateUrl: './kiosk.html',
  styleUrl: './kiosk.css',
  imports: [ProductDetail, ButtonDirective, NgOptimizedImage],
})
export class Kiosk {
  protected readonly t = injectT();
  private readonly router = inject(Router);

  /**
   * The header buttons style their own hover, so PrimeNG's must not paint over it. A field rather
   * than an inline literal because both buttons bind the same object — Angular hoists a constant
   * literal into a cached slot either way, so this is about saying it once, not change detection.
   */
  protected readonly noHoverFill = {
    'text.primary.hover.background': 'transparent',
    'text.primary.active.background': 'transparent',
  };

  /**
   * Tailwind's `sm`, deciding whether the exit button carries its word or just its glyph. A signal
   * rather than the `hidden sm:block` it used to hang on — DESIGN-SYSTEM.md owns why.
   *
   * `sm` and not `lg` like the product list: this header holds two buttons, not four, so the word
   * fits as soon as the phone does. The camera toggle beside it had `iconOnly` all along.
   */
  protected readonly exitLabelVisible = mediaQuerySignal(BREAKPOINT.atLeastSm);

  protected readonly selectedProductShortCode = signal<string | null>(null);
  protected readonly detailDrawerVisible = signal(false);
  protected readonly isScanning = signal(false);

  private readonly productDetailComponent = viewChild(ProductDetail);

  // Nothing on this screen takes typed input, so the reader may swallow what it consumes.
  protected readonly scanner = injectScanner({
    intercept: true,
    handle: (code) => this.showProduct(code),
  });

  private showProduct(code: string): void {
    this.flash();
    if (isDevMode()) console.log(`[Kiosk] scanned [${new Date().toISOString()}]:`, code);
    const sameCode = this.selectedProductShortCode() === code;
    this.selectedProductShortCode.set(code);
    this.detailDrawerVisible.set(true);
    // The drawer covers the viewfinder. Suspend rather than stop, so closing it brings the camera
    // back without the user pressing the button again.
    this.scanner.camera.suspend();
    // Same product rescanned — shortCode input didn't change, resource won't auto-refetch.
    if (sameCode) {
      this.productDetailComponent()?.reloadProduct();
    }
  }

  /**
   * A timer, not a signal derivation, so `effect` is the wrong tool and `setTimeout` is right — but
   * it has to be cancelled: scanning a second item mid-flash would otherwise let the first item's
   * timer darken the screen while the second flash is still meant to be lit.
   */
  private flashTimer?: ReturnType<typeof setTimeout>;

  constructor() {
    // The last timer has no successor to clear it, so leaving the screen mid-flash would fire it
    // against a destroyed component.
    inject(DestroyRef).onDestroy(() => clearTimeout(this.flashTimer));
  }

  private flash(): void {
    clearTimeout(this.flashTimer);
    this.isScanning.set(true);
    this.flashTimer = setTimeout(() => this.isScanning.set(false), FLASH_MS);
  }

  protected onDetailVisibleChange(visible: boolean): void {
    this.detailDrawerVisible.set(visible);
    if (visible) return;
    void this.scanner.camera.resume();
  }

  protected exitKiosk(): void {
    this.scanner.camera.stop();
    this.router.navigate(['/home']);
  }
}
