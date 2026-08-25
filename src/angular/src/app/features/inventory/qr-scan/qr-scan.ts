import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  numberAttribute,
  OnInit,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { InventoryStocksService } from '@core/api/inventory-stocks/inventory-stocks.service';
import type {
  InventoryStockStatus,
  ParticipantSummaryDto,
  QrScanCodeType,
  QrScanItemDto,
  QrScanLiveDto,
} from '@core/api/models';
import { injectT, LanguageManager } from '@core/i18n';
import { injectScanner } from '@core/scanning';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PRODUCT_CODE_MAX_LENGTH, PRODUCT_CODE_MIN_LENGTH } from '@core/constants';
import { AppDialog, EmptyState, PageHeader, UserName } from '@shared/ui';
import { getKaratLabel } from '@shared/utils/product-helpers';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Chip } from 'primeng/chip';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { Tag } from 'primeng/tag';
import { TagSeverity } from 'primeng/types/tag';

import { lastValueFrom } from 'rxjs';
import { parseSseData } from '@core/utils/sse.utils';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { applyParticipantJoined, applyQrScanItem, openQrScanStream } from '../inventory-sse.utils';

type WithRelativeTime<T> = T & { relativeTime: string };
type FeedItemView = WithRelativeTime<QrScanItemDto> & { scannedByLabel: string };
type ParticipantView = WithRelativeTime<ParticipantSummaryDto>;

@Component({
  selector: 'app-qr-scan',
  imports: [
    AppDialog,
    EmptyState,
    PageHeader,
    ButtonDirective,
    Card,
    Chip,
    InputText,
    Message,
    ProgressBar,
    Tag,
    UserName,
  ],
  templateUrl: './qr-scan.html',
})
export class QrScan implements OnInit {
  protected readonly scanId = input.required({ transform: numberAttribute });
  private readonly api = inject(InventoryStocksService);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly session = inject(SessionStore);
  protected readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  private readonly language = inject(LanguageManager);
  protected readonly t = injectT();
  protected readonly karatLabel = getKaratLabel;
  /** For the manual-entry input's `maxlength` — the same cap the server puts on `Product.Code`. */
  protected readonly maxCodeLength = PRODUCT_CODE_MAX_LENGTH;

  private eventSource: EventSource | null = null;

  protected readonly liveData = signal<QrScanLiveDto | null>(null);
  protected readonly items = signal<QrScanItemDto[]>([]);

  // Keeps "1 minute ago" counting while the feed sits open — shared with the notification bell so
  // the two elapsed-time surfaces cannot drift apart. See `injectMinuteTick`.
  private readonly tick = injectMinuteTick();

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

  protected readonly manualEntryVisible = signal(false);
  protected readonly manualCode = signal('');

  // Derived from liveData — no need for a separate signal.
  protected readonly stopped = computed(() => {
    const s = this.liveData()?.status;
    return s === 'Closed' || s === 'Canceled';
  });

  /**
   * The reader is live for as long as the session can take items: not once it is closed or
   * cancelled, and not while the manual-entry dialog has the keyboard.
   */
  protected readonly scanner = injectScanner({
    intercept: true,
    enabled: computed(() => !this.stopped() && !this.manualEntryVisible()),
    handle: (code, source) => {
      // The camera lives in a modal here, one code per opening — its feed covers the live one
      // behind it. A no-op when the code came from the reader instead.
      this.scanner.camera.stop();
      // A reader reads the QR label, which carries the ShortCode. Manual entry is someone reading
      // the printed product code off the tag — a different lookup on the backend.
      return this.register(code, source === 'typed' ? 'ProductCode' : 'ShortCode');
    },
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
    return !!data && (this.session.isAnyAdmin() || data.createdBy === this.session.user()?.id);
  });

  protected readonly statusSeverity = computed<TagSeverity>(() => {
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
    this.destroyRef.onDestroy(() => {
      this.eventSource?.close();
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
  }

  // ─── SSE ──────────────────────────────────────────────────────────────────

  private connectSse(scanId: number): void {
    const es = openQrScanStream(scanId, {
      initialState: (data) => {
        this.liveData.set(data);
        this.items.set((data.recentItems ?? []).map((i) => ({ ...i })));
      },
      scanItem: (item) => {
        this.items.update((list) => [item, ...list].slice(0, 30));
        this.liveData.update((d) => applyQrScanItem(d, item));
      },
      participantJoined: (p) => this.liveData.update((d) => applyParticipantJoined(d, p)),
    });

    es.addEventListener('status-changed', (e: MessageEvent) => {
      const parsed = parseSseData<{ status: InventoryStockStatus }>(e);
      if (!parsed) return;

      // Update liveData so `stopped` computed and `statusSeverity` both react.
      const { status } = parsed;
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

    this.eventSource = es;
  }

  // ─── Scanner submit ────────────────────────────────────────────────────────

  /**
   * Returned, not fire-and-forget: `injectScanner` queues on this promise, so a second item swept
   * a moment later waits its turn instead of being dropped while the first is still registering.
   */
  private register(code: string, codeType: QrScanCodeType): Promise<void> {
    return lastValueFrom(this.api.registerQrScanItem(this.scanId(), { code, codeType }));
  }

  // ─── Manual entry dialog ──────────────────────────────────────────────────

  protected openManualEntry(): void {
    this.manualCode.set('');
    this.manualEntryVisible.set(true);
  }

  protected closeManualEntry(): void {
    this.manualEntryVisible.set(false);
    this.manualCode.set('');
  }

  protected submitManualEntry(): void {
    const code = this.manualCode().trim();
    if (!code) return;

    // Through the scanner like everything else — it queues this behind any scan still in flight,
    // tells the handler it was typed so the lookup goes to `ProductCode`, and owns the floor. A
    // refusal keeps the dialog open with the text intact, so the correction is one keystroke.
    if (!this.scanner.submit(code)) {
      this.toast.warn(
        this.t('validation.minLength', {
          field: this.t('inventory.scan.qr.manualEntryLabel'),
          minLength: PRODUCT_CODE_MIN_LENGTH,
        }),
      );
      return;
    }

    this.closeManualEntry();
  }

  // ─── Actions ──────────────────────────────────────────────────────────────

  protected onFinalize(): void {
    this.confirm.confirmAction(() => this.api.finalizeQrScan(this.scanId()), {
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
    this.confirm.confirmAction(() => this.api.cancelQrScan(this.scanId()), {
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
    return participant.userId === this.session.user()?.id;
  }

  private computeRelative(iso: string | null | undefined): string {
    return formatRelativeTime(iso, this.language.currentDateFnsLocale());
  }

  private computeScannedByLabel(item: QrScanItemDto): string {
    const name = item.scannedBy?.displayName;
    if (!name) return '—';
    const me = this.session.user();
    if (me && name === (me.fullName ?? me.email ?? '')) {
      return this.t('inventory.scan.qr.youLabel');
    }
    return name;
  }
}
