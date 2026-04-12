import { Location } from '@angular/common';
import { Component, DestroyRef, inject, isDevMode, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { BarcodeScannerService, extractBarcode } from '@core/services/barcode-scanner.service';
import { CameraScannerService } from '@core/services/camera-scanner.service';
import { ProductDetail } from '@features/products/product-detail/product-detail';
import { ButtonModule } from 'primeng/button';
import { filter, map, merge, startWith, Subject, Subscription, switchMap, tap, timer } from 'rxjs';

/**
 * Full-screen kiosk for in-store barcode scanning.
 *
 * Supports two input modes that feed into a single merged stream:
 *
 * 1. **HID scanner** — a physical barcode reader acting as a keyboard.
 *    Always active; keystrokes are intercepted at capture phase.
 *
 * 2. **Camera scanner** — uses the device camera + BarcodeDetector API
 *    (ZXing WASM polyfill for cross-browser support). Toggled on/off
 *    by the user via the camera button in the header.
 */
@Component({
  selector: 'app-kiosk',
  templateUrl: './kiosk.html',
  styleUrl: './kiosk.css',
  imports: [ProductDetail, ButtonModule],
})
export class KioskComponent {
  protected readonly t = injectT();
  private readonly barcodeScanner = inject(BarcodeScannerService);
  protected readonly cameraScanner = inject(CameraScannerService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly currentShortCode = signal<string | null>(null);
  protected readonly drawerVisible = signal(false);
  protected readonly isScanning = signal(false);
  protected readonly cameraMode = signal(false);

  private readonly productDetail = viewChild(ProductDetail);

  /** Camera detection codes are pushed here and merged with HID scans. */
  private readonly cameraScan$ = new Subject<string>();
  private cameraSub?: Subscription;
  private toggling = false;

  constructor() {
    // Merge HID barcode scanner + camera scanner into one stream.
    // Both produce extracted short codes and trigger the same flash animation.
    merge(this.barcodeScanner.scans$({ intercept: true }), this.cameraScan$)
      .pipe(
        tap((code) => {
          if (isDevMode()) console.log(`[Kiosk] scanned [${new Date().toISOString()}]:`, code);
          this.currentShortCode.set(code);
          this.drawerVisible.set(true);
          // Always reload for fresh exchange rates.
          // Angular coalesces a params change + reload() into a single fetch, so no double call.
          this.productDetail()?.reloadProduct();
          // Use createUrlTree to let the router encode the path segment safely.
          this.location.replaceState(
            this.router.serializeUrl(this.router.createUrlTree(['/product', code])),
          );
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

    this.destroyRef.onDestroy(() => this.stopCamera());
  }

  /** Toggles camera-based scanning on/off. */
  protected async toggleCamera(): Promise<void> {
    if (this.toggling) return;
    this.toggling = true;
    try {
      if (this.cameraMode()) {
        this.stopCamera();
        return;
      }

      const ok = await this.cameraScanner.open();
      if (!ok) return;
      this.cameraMode.set(true);
    } finally {
      this.toggling = false;
    }
  }

  /**
   * Called by the (loadedmetadata) event on the camera `<video>` element.
   * Starts the barcode detection loop once the video feed is ready.
   * Also handles the edge case where readyState is already sufficient
   * (loadedmetadata fired before the listener was attached).
   */
  protected onVideoReady(video: HTMLVideoElement): void {
    if (this.cameraSub) return;
    this.cameraSub = this.cameraScanner
      .scan(video)
      .pipe(
        map(extractBarcode),
        filter((code): code is string => code !== null),
      )
      .subscribe({
        next: (code) => this.cameraScan$.next(code),
        error: () => this.stopCamera(),
      });
  }

  protected onDetailVisibleChange(visible: boolean): void {
    this.drawerVisible.set(visible);
    if (!visible) {
      this.location.replaceState('/kiosk');
    }
  }

  protected exitKiosk(): void {
    this.stopCamera();
    this.router.navigate(['/home']);
  }

  private stopCamera(): void {
    this.cameraSub?.unsubscribe();
    this.cameraSub = undefined;
    this.cameraScanner.stop();
    this.cameraMode.set(false);
  }
}
