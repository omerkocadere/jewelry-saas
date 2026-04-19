import { Location } from '@angular/common';
import { Component, DestroyRef, inject, isDevMode, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { injectT } from '@core/i18n';
import { BarcodeScannerService, extractBarcode } from '@core/services/barcode-scanner.service';
import { CameraScannerService } from '@core/services/camera-scanner.service';
import { ThemeService } from '@core/services/theme.service';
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
  protected readonly themeService = inject(ThemeService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly selectedProductShortCode = signal<string | null>(null);
  protected readonly detailDrawerVisible = signal(false);
  protected readonly isScanning = signal(false);
  protected readonly cameraMode = signal(false);

  private readonly productDetailComponent = viewChild(ProductDetail);

  /** Camera detection codes are pushed here and merged with HID scans. */
  private readonly cameraScan$ = new Subject<string>();
  private cameraSub?: Subscription;
  private toggling = false;

  constructor() {
    // Merge HID barcode scanner + camera scanner into one stream.
    // Both produce extracted short codes and trigger the same flash animation.
    merge(this.barcodeScanner.scans$({ intercept: true }), this.cameraScan$)
      .pipe(
        tap((code) => this.showProduct(code)),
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

  private showProduct(code: string): void {
    if (isDevMode()) console.log(`[Kiosk] scanned [${new Date().toISOString()}]:`, code);
    const sameCode = this.selectedProductShortCode() === code;
    this.selectedProductShortCode.set(code);
    this.detailDrawerVisible.set(true);
    // Pause (not stop) so cameraMode stays true — drawer close will restart it.
    if (this.cameraMode()) this.pauseCamera();
    // createUrlTree encodes the path segment safely (handles special chars in codes).
    this.location.replaceState(
      this.router.serializeUrl(this.router.createUrlTree(['/product', code])),
    );
    // Same product rescanned — shortCode input didn't change, resource won't auto-refetch.
    if (sameCode) {
      this.productDetailComponent()?.reloadProduct();
    }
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
    this.detailDrawerVisible.set(visible);
    if (!visible) {
      this.location.replaceState('/kiosk');
      if (this.cameraMode()) {
        this.cameraScanner.open().then((ok) => {
          if (!ok) this.stopCamera();
        });
      }
    }
  }

  protected exitKiosk(): void {
    this.stopCamera();
    this.router.navigate(['/home']);
  }

  /** Stops hardware + subscription but keeps cameraMode=true so drawer close can restart. */
  private pauseCamera(): void {
    this.cameraSub?.unsubscribe();
    this.cameraSub = undefined;
    this.cameraScanner.stop();
  }

  /** Full shutdown: hardware + subscription + cameraMode reset. */
  private stopCamera(): void {
    this.pauseCamera();
    this.cameraMode.set(false);
  }
}
