import {
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  numberAttribute,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import {
  API_BASE_URL,
  InventoryStocksClient,
  InventoryStockStatus,
  ParticipantSummaryDto,
  QrScanCodeType,
  QrScanItemDto,
  QrScanLiveDto,
} from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { BarcodeScanner } from '@core/hardware';
import { injectT } from '@core/i18n';
import { CameraScanner } from '@core/media';
import { PageHeader } from '@shared/ui';
import { formatDistanceToNow } from 'date-fns';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { ChipModule } from 'primeng/chip';
import { DialogModule } from 'primeng/dialog';
import { InputGroupModule } from 'primeng/inputgroup';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { ProgressBarModule } from 'primeng/progressbar';
import { Tag, TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { finalize, interval, Subscription } from 'rxjs';

type WithRelativeTime<T> = T & { relativeTime: string };
type FeedItemView = WithRelativeTime<QrScanItemDto> & { scannedByLabel: string };
type ParticipantView = WithRelativeTime<ParticipantSummaryDto>;

@Component({
  selector: 'app-qr-scan',
  imports: [
    PageHeader,
    ButtonModule,
    Card,
    ChipModule,
    DialogModule,
    InputGroupModule,
    InputTextModule,
    MessageModule,
    ProgressBarModule,
    TagModule,
    TooltipModule,
  ],
  templateUrl: './qr-scan.html',
})
export class QrScan implements OnInit {
  protected readonly scanId = input.required({ transform: numberAttribute });
  private readonly api = inject(InventoryStocksClient);
  private readonly apiBaseUrl = inject(API_BASE_URL);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private readonly barcodeScanner = inject(BarcodeScanner);
  protected readonly cameraScanner = inject(CameraScanner);
  protected readonly core = inject(CoreContext);
  protected readonly t = injectT();

  private eventSource: EventSource | null = null;
  private cameraSub: Subscription | undefined;
  private toggling = false;

  protected readonly liveData = signal<QrScanLiveDto | null>(null);
  protected readonly items = signal<QrScanItemDto[]>([]);

  // Fires every 60 s to refresh relative time strings (e.g. "1 minute ago").
  // Using a computed signal ensures the value is memoized within a single CD
  // cycle, preventing NG0100 from method calls returning different values in
  // Angular's two-pass verification check.
  private readonly tick = toSignal(interval(60_000), { initialValue: 0 });

  protected readonly feedItems = computed<FeedItemView[]>(() => {
    this.tick();
    return this.items().map((item) => ({
      ...item,
      relativeTime: this.computeRelative(item.scannedAt),
      scannedByLabel: this.computeScannedByLabel(item),
    }));
  });

  protected readonly participantsView = computed<ParticipantView[]>(() => {
    this.tick();
    return (this.liveData()?.participants ?? []).map((p) => ({
      ...p,
      relativeTime: this.computeRelative(p.lastScanAt),
    }));
  });

  protected readonly registering = signal(false);
  protected readonly cameraOpen = signal(false);
  protected readonly manualEntryVisible = signal(false);
  protected readonly manualCode = signal('');

  // Derived from liveData — no need for a separate signal.
  protected readonly stopped = computed(() => {
    const s = this.liveData()?.status;
    return s === 'Closed' || s === 'Canceled';
  });

  protected readonly pageTitle = computed(() => {
    const store = this.liveData()?.storeName;
    const base = this.t('inventory.scan.qr.liveTitle');
    return store ? `${base} — ${store}` : base;
  });

  protected readonly progressPercent = computed(() => {
    const d = this.liveData();
    if (!d?.totalProducts) return 0;
    return Math.min(100, Math.round((d.scannedUniqueProducts / d.totalProducts) * 100));
  });

  protected readonly canManage = computed(() => {
    const data = this.liveData();
    return (
      !!data &&
      (this.core.session.isAnyAdmin() || data.createdByUserId === this.core.session.user()?.id)
    );
  });

  protected readonly statusSeverity = computed<NonNullable<Tag['severity']>>(() => {
    switch (this.liveData()?.status) {
      case 'Open':
        return 'success';
      case 'Closed':
        return 'secondary';
      case 'Canceled':
        return 'danger';
      default:
        return 'info';
    }
  });

  constructor() {
    // Pause the barcode scanner while manual entry dialog is open.
    effect((onCleanup) => {
      if (this.manualEntryVisible()) {
        this.barcodeScanner.pause();
        onCleanup(() => this.barcodeScanner.resume());
      }
    });

    this.destroyRef.onDestroy(() => {
      this.eventSource?.close();
      this.cameraSub?.unsubscribe();
      this.cameraScanner.stop();
      this.closeManualEntry();
    });
  }

  ngOnInit(): void {
    const scanId = this.scanId();
    if (Number.isNaN(scanId) || scanId <= 0) {
      this.router.navigate(['/inventory']);
      return;
    }

    // Idempotent join — suppress only "ScanNotOpen" (user is viewing a historical/read-only
    // session; SSE initial-state will reflect the closed status). All other errors (e.g. scan
    // not found, network failure) propagate to the global error interceptor for a toast.
    this.api.joinQrScan(scanId).pipe(takeUntilDestroyed(this.destroyRef)).subscribe();

    this.connectSse(scanId);

    this.barcodeScanner
      .scans$({ intercept: true })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((code) => {
        if (!this.stopped()) this.submitCode(code, 'ShortCode');
      });
  }

  // ─── SSE ──────────────────────────────────────────────────────────────────

  private connectSse(scanId: number): void {
    const es = new EventSource(`${this.apiBaseUrl}/api/InventoryStocks/qr/${scanId}/events`, {
      withCredentials: true,
    });

    es.addEventListener('initial-state', (e: MessageEvent) => {
      const data = JSON.parse(e.data) as QrScanLiveDto;
      this.liveData.set(data);
      this.items.set((data.recentItems ?? []).map((i) => ({ ...i })));
    });

    es.addEventListener('scan-item', (e: MessageEvent) => {
      const item = JSON.parse(e.data) as QrScanItemDto;
      this.items.update((list) => [item, ...list].slice(0, 30));
      this.liveData.update((d) => {
        if (!d) return d;
        const participants = d.participants.map((p) =>
          p.userId === item.scannedByUserId
            ? { ...p, scansCount: p.scansCount + 1, lastScanAt: item.scannedAt }
            : p
        );
        return {
          ...d,
          scannedUniqueProducts: item.isDuplicate
            ? d.scannedUniqueProducts
            : d.scannedUniqueProducts + 1,
          participants,
        };
      });
    });

    es.addEventListener('participant-joined', (e: MessageEvent) => {
      const participant = JSON.parse(e.data) as ParticipantSummaryDto;
      this.liveData.update((d) => {
        if (!d) return d;
        if (d.participants.some((p) => p.userId === participant.userId)) return d;
        return { ...d, participants: [...d.participants, participant] };
      });
    });

    es.addEventListener('status-changed', (e: MessageEvent) => {
      const { status } = JSON.parse(e.data) as { status: InventoryStockStatus };
      // Update liveData so `stopped` computed and `statusSeverity` both react.
      this.liveData.update((d) => (d ? { ...d, status } : d));
      es.close();
      this.eventSource = null;
      // SSE event reaches all connected clients (actor + watchers). Navigate everyone.
      if (status === 'Closed') {
        void this.router.navigate(['/inventory', scanId]);
      } else if (status === 'Canceled') {
        void this.router.navigate(['/inventory']);
      }
    });

    es.onerror = () => {
      // EventSource auto-reconnects on transient errors — no manual action needed.
    };

    this.eventSource = es;
  }

  // ─── Scanner submit ────────────────────────────────────────────────────────

  private submitCode(code: string, codeType: QrScanCodeType): void {
    const trimmed = code.trim();
    if (!trimmed || this.registering()) return;
    this.registering.set(true);

    this.api
      .registerQrScanItem(this.scanId(), { code: trimmed, codeType })
      .pipe(finalize(() => this.registering.set(false)))
      .subscribe();
  }

  // ─── Manual entry dialog ──────────────────────────────────────────────────

  protected openManualEntry(): void {
    this.manualCode.set('');
    this.manualEntryVisible.set(true);
  }

  protected closeManualEntry(): void {
    if (!this.manualEntryVisible()) return; // guard against double-call from (onHide)
    this.manualEntryVisible.set(false);
    this.manualCode.set('');
  }

  protected submitManualEntry(): void {
    const code = this.manualCode().trim();
    this.closeManualEntry();
    if (code) this.submitCode(code, 'ProductCode');
  }

  // ─── Camera ───────────────────────────────────────────────────────────────

  protected async toggleCamera(): Promise<void> {
    if (this.toggling) return;
    this.toggling = true;
    try {
      if (this.cameraOpen()) {
        this.closeCamera();
        return;
      }
      const ok = await this.cameraScanner.open();
      if (!ok) return;
      this.cameraOpen.set(true);
    } finally {
      this.toggling = false;
    }
  }

  protected onCameraVideoReady(video: HTMLVideoElement): void {
    if (this.cameraSub) return;
    this.cameraSub = this.cameraScanner
      .scanBarcodes$(video)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (code) => {
          this.closeCamera();
          this.submitCode(code, 'ShortCode');
        },
        error: () => this.closeCamera(),
      });
  }

  protected closeCamera(): void {
    this.cameraSub?.unsubscribe();
    this.cameraSub = undefined;
    this.cameraScanner.stop();
    this.cameraOpen.set(false);
  }

  // ─── Actions ──────────────────────────────────────────────────────────────

  protected onFinalize(): void {
    this.core.confirm.confirmAction(() => this.api.finalizeQrScan(this.scanId()), {
      header: this.t('inventory.scan.qr.confirmFinalizeTitle'),
      message: this.t('inventory.scan.qr.confirmFinalizeBody'),
      severity: 'success',
      acceptLabel: this.t('inventory.scan.qr.finalizeButton'),
      acceptIcon: 'pi pi-check',
      acceptSeverity: 'success',
      successMessage: this.t('inventory.scan.qr.finalizeSuccess'),
      // SSE status-changed event handles navigation for all connected clients.
    });
  }

  protected onCancel(): void {
    this.core.confirm.confirmAction(() => this.api.cancelQrScan(this.scanId()), {
      header: this.t('inventory.scan.qr.confirmCancelTitle'),
      message: this.t('inventory.scan.qr.confirmCancelBody'),
      severity: 'error',
      acceptLabel: this.t('inventory.scan.qr.cancelButton'),
      acceptIcon: 'pi pi-times',
      acceptSeverity: 'danger',
      successMessage: this.t('inventory.scan.qr.cancelSuccess'),
      // SSE status-changed event handles navigation for all connected clients.
    });
  }

  protected onBack(): void {
    this.router.navigate(['/inventory']);
  }

  // ─── Helpers ──────────────────────────────────────────────────────────────

  protected isMe(participant: ParticipantSummaryDto): boolean {
    return participant.userId === this.core.session.user()?.id;
  }


  private computeRelative(iso: string | null | undefined): string {
    if (!iso) return '';
    try {
      return formatDistanceToNow(new Date(iso), {
        locale: this.core.language.currentDateFnsLocale(),
        addSuffix: true,
      });
    } catch {
      return '';
    }
  }


  private computeScannedByLabel(item: QrScanItemDto): string {
    if (!item.scannedByUserName) return '—';
    const me = this.core.session.user();
    if (me && item.scannedByUserName === (me.fullName ?? me.email ?? '')) {
      return this.t('inventory.scan.qr.youLabel');
    }
    return item.scannedByUserName;
  }
}
