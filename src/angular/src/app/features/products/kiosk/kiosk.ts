import { Location } from '@angular/common';
import { Component, inject, isDevMode, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { map, startWith, switchMap, tap, timer } from 'rxjs';
import { injectT } from '@core/i18n';
import { BarcodeScannerService } from '@core/services/barcode-scanner.service';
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
  private readonly barcodeScanner = inject(BarcodeScannerService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  protected readonly currentShortCode = signal<string | null>(null);
  protected readonly drawerVisible = signal(false);
  protected readonly isScanning = signal(false);

  constructor() {
    // Capture phase: swallows all non-Escape keystrokes before they reach any
    // child element. Escape is passed through so PrimeNG drawer can close on Esc.
    //
    // tap: handles the real work on every scan (signal updates, URL sync).
    // switchMap: drives the flash animation — emits true immediately, then false
    //   after 800 ms. If a new scan arrives before 800 ms, switchMap automatically
    //   cancels the previous timer and restarts. No setTimeout tracking needed.
    this.barcodeScanner
      .scans$({ intercept: true })
      .pipe(
        tap((code) => {
          if (isDevMode()) console.log('[Kiosk] scanned:', code);
          this.currentShortCode.set(code);
          this.drawerVisible.set(true);
          this.location.replaceState('/product/' + code);
        }),
        switchMap(() =>
          timer(800).pipe(
            map(() => false),
            startWith(true),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((v) => this.isScanning.set(v));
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
