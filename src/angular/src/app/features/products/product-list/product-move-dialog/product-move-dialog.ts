import { Component, computed, DestroyRef, effect, inject, input, linkedSignal, model, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ProductsClient, ProductSummaryDto, ScanCodeType, TransferRequestsClient } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { extractBarcode } from '@core/hardware';
import { injectT } from '@core/i18n';
import { CameraScanner } from '@core/media';
import { TransferAlertsStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { ImageModule } from 'primeng/image';
import { InputTextModule } from 'primeng/inputtext';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TabsModule } from 'primeng/tabs';
import { TextareaModule } from 'primeng/textarea';
import { TooltipModule } from 'primeng/tooltip';
import { finalize, Subscription } from 'rxjs';

/** Minimal shape needed to display and submit a product in the move dialog. */
interface MoveItem {
  id: number;
  code: string;
  productName?: string | null;
  storeId: number;
  storeName: string;
  thumbnailUrl?: string | null;
  previewUrl?: string | null;
}

/** Active tab — 'hid' for HID/camera scanner, 'code' for manual keyboard entry. */
type ScanMode = 'hid' | 'code';

@Component({
  selector: 'app-product-move-dialog',
  templateUrl: './product-move-dialog.html',
  imports: [FormsModule, DialogModule, ButtonModule, ImageModule, SelectModule, InputTextModule, TextareaModule, TableModule, TabsModule, TooltipModule],
})
export class ProductMoveDialog {
  readonly visible = model<boolean>(false);
  /** Pre-selected products. Defaults to empty so the dialog can be opened in scan-first mode. */
  readonly selectedProducts = input<ProductSummaryDto[]>([]);
  readonly moved = output<void>();

  private readonly transferClient = inject(TransferRequestsClient);
  private readonly productsClient = inject(ProductsClient);
  private readonly toast = inject(ToastHelper);
  private readonly lookupService = inject(LookupData);
  private readonly transferAlerts = inject(TransferAlertsStore);
  protected readonly cameraScanner = inject(CameraScanner);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  // All dialog state resets when visible changes — linkedSignal guarantees this.
  readonly scanMode = linkedSignal<boolean, ScanMode>({ source: this.visible, computation: () => 'hid' });
  readonly targetStoreId = linkedSignal<boolean, number | null>({ source: this.visible, computation: () => null });
  readonly description = linkedSignal<boolean, string>({ source: this.visible, computation: () => '' });

  // Product list — seeded from the input on open; can be mutated by scanning/removing.
  readonly products = linkedSignal<boolean, MoveItem[]>({
    source: this.visible,
    computation: () =>
      this.selectedProducts().map((p) => ({
        id: p.id,
        code: p.code,
        productName: p.productName,
        storeId: p.storeId,
        storeName: p.storeName,
        thumbnailUrl: p.mainImage?.smallUrl ?? null,
        previewUrl: p.mainImage?.largeUrl ?? p.mainImage?.mediumUrl ?? null,
      })),
  });

  // Source store is always inferred from the first product — never set explicitly.
  readonly sourceStoreId = computed(() => this.products()[0]?.storeId ?? null);
  readonly sourceStoreName = computed(() => this.products()[0]?.storeName ?? null);

  readonly availableStores = computed(() =>
    this.lookupService.stores().filter((s) => s.id !== this.sourceStoreId()),
  );

  // Code entry tab state
  readonly scanCode = signal('');
  readonly scanLoading = signal(false);
  readonly scanError = signal<string | null>(null);
  readonly inProgress = signal(false);
  readonly cameraMode = signal(false);

  private cameraSubscription?: Subscription;
  private toggling = false;

  // ── HID scan interceptor ────────────────────────────────────────────────────
  // Active only in 'hid' tab. In that tab there are no text input fields, so we
  // can intercept ALL printable chars without timing heuristics — any char+Enter
  // sequence is a scan. The description textarea is exempt: while it has focus
  // the user is typing a note, not scanning.
  private _buf = '';

  private readonly _captureKeydown = (e: KeyboardEvent): void => {
    if (!this.visible()) {
      this._buf = '';
      return;
    }
    // Code tab: user types product codes manually — don't intercept anything.
    if (this.scanMode() !== 'hid') return;

    // Description textarea focused: user is typing a note — let chars through.
    const active = document.activeElement;
    if (active?.tagName === 'TEXTAREA' || active?.tagName === 'INPUT') return;

    if (e.key === 'Enter') {
      e.preventDefault();
      e.stopPropagation();
      const code = extractBarcode(this._buf.trim());
      this._buf = '';
      if (code) this.scanProduct(code, 'Auto');
      return;
    }

    if (e.key.length !== 1) return;

    // Intercept every printable char — buffer it for the upcoming Enter.
    e.preventDefault();
    e.stopPropagation();
    this._buf += e.key;
  };

  constructor() {
    document.addEventListener('keydown', this._captureKeydown, true);
    this.destroyRef.onDestroy(() => document.removeEventListener('keydown', this._captureKeydown, true));

    effect(() => {
      if (this.scanMode() === 'code') {
        setTimeout(() => (document.getElementById('scanInput') as HTMLInputElement)?.focus(), 0);
      }
    });
  }

  /** Code tab — manual text entry: scan on Enter. */
  protected onScanKeydown(event: KeyboardEvent): void {
    if (event.key !== 'Enter') return;
    event.preventDefault();
    const code = extractBarcode(this.scanCode().trim());
    if (code) this.scanProduct(code, 'ProductCode');
    this.scanCode.set('');
  }

  removeProduct(id: number): void {
    this.products.update((list) => list.filter((p) => p.id !== id));
    this.scanError.set(null);
  }

  scanProduct(code: string, codeType: ScanCodeType): void {
    if (this.scanLoading()) return;
    this.scanError.set(null);

    this.scanLoading.set(true);
    this.productsClient
      .scanProduct(code, codeType)
      .pipe(finalize(() => this.scanLoading.set(false)))
      .subscribe({
        next: (product) => {
          // Duplicate check by canonical product ID.
          if (this.products().some((p) => p.id === product.id)) {
            this.scanError.set(this.t('productMove.scanError.duplicate'));
            return;
          }
          // A sold product cannot be transferred.
          if (product.state === 'Sold') {
            this.scanError.set(this.t('productMove.scanError.sold'));
            return;
          }
          // All products in a single request must come from the same source store.
          const sourceId = this.sourceStoreId();
          if (sourceId !== null && product.storeId !== sourceId) {
            this.scanError.set(this.t('productMove.scanError.wrongStore'));
            return;
          }
          this.products.update((list) => [
            ...list,
            {
              id: product.id,
              code: product.code,
              productName: product.productName,
              storeId: product.storeId,
              storeName: product.storeName,
              thumbnailUrl: product.images?.[0]?.smallUrl ?? null,
              previewUrl: product.images?.[0]?.largeUrl ?? product.images?.[0]?.mediumUrl ?? null,
            },
          ]);
        },
      });
  }

  /** Toggles camera-based scanning on/off. */
  async toggleCamera(): Promise<void> {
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
   * Called by the video element's (loadedmetadata) and (canplay) events.
   * Starts the detection loop once the stream is ready.
   */
  protected onVideoReady(video: HTMLVideoElement): void {
    if (this.cameraSubscription) return;
    this.cameraSubscription = this.cameraScanner
      .scanBarcodes$(video)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (code) => this.scanProduct(code, 'Auto'),
        error: () => this.stopCamera(),
      });
  }

  private stopCamera(): void {
    this.cameraSubscription?.unsubscribe();
    this.cameraSubscription = undefined;
    this.cameraScanner.stop();
    this.cameraMode.set(false);
  }

  submit(): void {
    const targetStoreId = this.targetStoreId();
    if (!targetStoreId || this.products().length === 0) return;
    this.inProgress.set(true);
    this.transferClient
      .createTransferRequest({
        targetStoreId,
        productIds: this.products().map((p) => p.id),
        description: this.description() || null,
      })
      .pipe(finalize(() => this.inProgress.set(false)))
      .subscribe(() => {
        this.toast.success(this.t('transferRequest.createSuccess'));
        this.transferAlerts.refresh();
        this.visible.set(false);
        this.moved.emit();
      });
  }
}
