import { Location } from '@angular/common';
import { Component, inject, isDevMode, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { BarcodeScannerService } from '@core/services/barcode-scanner.service';
import { ThemeService } from '@core/services/theme.service';
import { ProductDetail } from '@features/products/product-detail/product-detail';

/**
 * Full-screen kiosk for in-store barcode scanning.
 *
 * The scanner acts as a HID keyboard: fires rapid keydown events and terminates
 * every scan with Enter. This component accumulates those characters, extracts
 * the product short-code, and updates the embedded ProductDetail drawer —
 * without closing and reopening it between scans.
 */
@Component({
  selector: 'app-kiosk',
  templateUrl: './kiosk.html',
  styleUrl: './kiosk.css',
  imports: [ProductDetail],
})
export class KioskComponent {
  protected readonly t = injectT();
  protected readonly themeService = inject(ThemeService);
  private readonly barcodeScanner = inject(BarcodeScannerService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  protected readonly currentShortCode = signal<string | null>(null);
  protected readonly drawerVisible = signal(false);
  /** Drives the scan-received flash animation for ~800 ms after each successful scan. */
  protected readonly isScanning = signal(false);

  constructor() {
    // Capture phase: swallows all non-Escape keystrokes before they reach any
    // child element. Escape is passed through so PrimeNG drawer can close on Esc.
    this.barcodeScanner
      .scans$(true)
      .pipe(takeUntilDestroyed())
      .subscribe((code) => {
        if (isDevMode()) console.log('[Kiosk] scanned:', code);
        this.currentShortCode.set(code);
        this.drawerVisible.set(true);
        // Update the URL so users can copy the product link without triggering
        // an actual route change (kiosk component stays alive).
        this.location.replaceState('/product/' + code);
        // Trigger the CSS flash animation, then reset it after 800 ms.
        this.isScanning.set(true);
        setTimeout(() => this.isScanning.set(false), 800);
      });
  }

  /**
   * Called by ProductDetail's (visibleChange) output.
   * Syncs kiosk's drawerVisible signal and restores the /kiosk URL when the
   * drawer is closed, without triggering an actual route change.
   */
  protected onDetailVisibleChange(visible: boolean): void {
    this.drawerVisible.set(visible);
    if (!visible) {
      this.location.replaceState('/kiosk');
    }
  }

  protected exitKiosk(): void {
    this.router.navigate(['/home']);
  }
}
