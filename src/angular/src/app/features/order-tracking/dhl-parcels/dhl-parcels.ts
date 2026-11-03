import { formatDate } from '@angular/common';
import {
  Component,
  computed,
  effect,
  ElementRef,
  inject,
  LOCALE_ID,
  signal,
  viewChild,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import type {
  CarrierStep,
  DhlParcelListItemDto,
  DhlUploadDto,
  GetDhlParcelsParams,
  PaginatedListOfDhlParcelListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { InfiniteScroll, runBusy, TableState, ToastHelper } from '@core/ui';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, FilterPanel, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { lastValueFrom, map } from 'rxjs';
import { DatePresets } from '../date-presets';
import { CARRIER_STEPS, CARRIER_TAG_PT, carrierStepSeverity } from '../dhl-labels';
import { DhlAgreement } from './dhl-agreement';
import { DhlGuide } from './dhl-guide';
import { DhlMatchSheet } from './dhl-match-sheet';
import { describeOrders, injectMoney } from './dhl-orders';

/** Which parcels the list shows: those waiting for a person, or those tied to their orders. */
type ParcelTab = 'waiting' | 'tied';

/**
 * "Kargolar" — DHL's shipment report comes in here, and every parcel that could not find its order by itself waits here
 * for a person: no parcel that left may look unsent. The page uploads the report and sums up what became of its rows,
 * lists the waiting parcels with the order(s) that suit each best (one tap ties them), and opens a sheet for anything the
 * best offer does not fit ({@link DhlMatchSheet}). The tied parcels are a tab of their own, each with its order(s).
 *
 * <p>The route opens only while the tenant's DHL switch is on (`dhlOnGuard`); the endpoints refuse it otherwise.</p>
 */
@Component({
  selector: 'app-dhl-parcels',
  imports: [
    ButtonDirective,
    DatePicker,
    DatePresets,
    DhlAgreement,
    DhlGuide,
    DhlMatchSheet,
    EmptyState,
    FilterPanel,
    FormsModule,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    SIGNAL_FORM,
    Select,
    SelectButton,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './dhl-parcels.html',
  host: { class: 'block' },
})
export class DhlParcels {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  private readonly locale = inject(LOCALE_ID);
  protected readonly t = injectT();
  private readonly money = injectMoney();
  protected readonly carrierStepSeverity = carrierStepSeverity;
  protected readonly carrierTagPt = CARRIER_TAG_PT.wrap;
  protected readonly parcels = inject(
    TableState<DhlParcelListItemDto, PaginatedListOfDhlParcelListItemDto>,
  );

  private static defaults() {
    return {
      step: null as CarrierStep | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }
  private readonly criteria = signal(DhlParcels.defaults());
  protected readonly filterForm = form(this.criteria);

  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /**
   * The list's tab — not a filter: it says which list this is, and clearing the filters keeps it. It is in the address
   * (`?tab=tied`), so Back from a tied parcel's order comes back to the tied list; waiting, the default, leaves it out.
   */
  protected readonly tab = signal<ParcelTab>(
    this.route.snapshot.queryParamMap.get('tab') === 'tied' ? 'tied' : 'waiting',
  );

  constructor() {
    // Cards at every width, the next page read as the reader nears the end: a parcel is read and acted on one at a time.
    this.parcels
      .withInfiniteScroll()
      .withPageSize(20)
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(DhlParcels.defaults()),
        params: (f, page): GetDhlParcelsParams => ({
          ...page,
          Waiting: this.tab() === 'waiting',
          Steps: f.step ? [f.step] : undefined,
          From: formatDay(f.from),
          To: formatDay(f.to),
        }),
        // Suppressed: the page draws its own failure, with a retry.
        fetch: (params) => this.api.getDhlParcels(params, suppressErrors()),
      });

    effect(() => {
      const tab = this.tab() === 'tied' ? 'tied' : null;
      void this.router.navigate([], {
        relativeTo: this.route,
        queryParams: { tab },
        queryParamsHandling: 'merge',
        replaceUrl: true,
      });
    });
  }

  protected readonly stepOptions = computed(() =>
    CARRIER_STEPS.map((step) => ({
      label: this.t(`orderTracking.carrierStep.${step}`),
      value: step,
    })),
  );

  // ── the last upload, and the next ────────────────────────────────────────

  /** The latest upload's summary; null before the first. An upload hands its own answer here. */
  private readonly lastUploadResource = rxResource({
    stream: () => this.api.getLastDhlUpload().pipe(map((upload) => upload || null)),
  });
  private readonly lastUpload = valueOr(this.lastUploadResource, null);
  protected readonly summaryLoading = this.lastUploadResource.isLoading;

  protected readonly summary = computed(() => {
    const upload = this.lastUpload();
    return upload ? this.summaryOf(upload) : null;
  });

  private summaryOf(upload: DhlUploadDto) {
    const count = (key: string, value: number) =>
      this.t(`orderTracking.dhl.summary.${key}`, { count: value });
    return {
      at: formatDate(upload.uploadedAt, 'd MMM HH:mm', this.locale),
      by: [upload.uploadedBy, upload.fileName].filter(Boolean).join(' · '),
      rows: count('rows', upload.rows),
      tied: count('tied', upload.tied),
      updated: upload.updated > 0 ? count('updated', upload.updated) : null,
      waiting: count('waiting', upload.waiting),
      skipped:
        upload.skipped > 0
          ? this.t('orderTracking.dhl.summary.skipped', {
              count: upload.skipped,
              day: formatDate(parseDay(upload.lastRefusedShipDay), 'd MMM', this.locale),
            })
          : null,
      unreadable: upload.unreadable > 0 ? count('unreadable', upload.unreadable) : null,
      // Each row the file could not give as a parcel: where it is, its number, and why — the where and why are known
      // only in the answer to the upload itself.
      unreadRows: upload.unreadRows.map((row) =>
        [
          row.rowNumber ? this.t('orderTracking.dhl.unread.row', { row: row.rowNumber }) : null,
          row.trackingNumber,
          row.reason ? this.t(`orderTracking.dhl.unread.${row.reason}`) : null,
        ]
          .filter(Boolean)
          .join(' · '),
      ),
    };
  }

  protected readonly uploading = signal(false);
  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('fileInput');

  protected pickFile(): void {
    this.fileInput().nativeElement.click();
  }

  /**
   * The file picked: sent, its answer shown as the summary, and the list and its count read again. A refusal — not DHL's
   * report, the switch turned off, another upload still running — is toasted by the global interceptor with its reason.
   */
  protected async onFile(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // so the same file can be picked again: a later export of the day keeps its name
    if (!file || this.uploading()) return;

    await runBusy(
      this.uploading,
      async () =>
        this.lastUploadResource.set(await lastValueFrom(this.api.importDhlExport({ file }))),
      () => {
        this.toast.success(this.t('orderTracking.dhl.uploaded'));
        this.readAgain();
      },
    );
  }

  // ── the list ─────────────────────────────────────────────────────────────

  /**
   * Read again after an upload or a tie: the list from its first page — and with it the waiting count, which follows
   * every reload of the list (a retry and the panel's refresh included).
   */
  private readAgain(): void {
    this.parcels.reload();
  }

  /** How many wait, whatever the filters — the tab's number. One parcel a page: only the count is read. */
  private readonly waitingCountResource = rxResource({
    params: () => ({ reload: this.parcels.reloads() }),
    stream: () =>
      this.api
        .getDhlParcels({ Waiting: true, PageSize: 1 }, suppressErrors())
        .pipe(map((page) => page.totalCount)),
  });
  private readonly waitingCount = heldValue(this.waitingCountResource);

  protected readonly tabOptions = computed(() => {
    const count = this.waitingCount();
    return [
      {
        label:
          count === undefined
            ? this.t('orderTracking.dhl.tab.waiting')
            : this.t('orderTracking.dhl.tab.waitingCount', { count }),
        value: 'waiting' as ParcelTab,
      },
      { label: this.t('orderTracking.dhl.tab.tied'), value: 'tied' as ParcelTab },
    ];
  });

  protected readonly failure = computed(() =>
    this.parcels.viewFailed()
      ? problemMessage(this.parcels.error(), this.t('orderTracking.dhl.loadFailed'))
      : null,
  );

  /** Known to have had no upload yet — not merely a summary still on its way, or one that failed. */
  private readonly neverUploaded = computed(
    () => this.lastUploadResource.hasValue() && this.lastUpload() === null,
  );

  /**
   * What an empty list says. Before the first upload neither list can say anything of the parcels — "every parcel is
   * tied" would be a lie told to the one who has not sent DHL's report yet — so both point at the upload.
   */
  protected readonly emptyMessage = computed(() => {
    if (this.neverUploaded()) return this.t('orderTracking.dhl.emptyNoUpload');
    return this.t(
      this.tab() === 'waiting' ? 'orderTracking.dhl.emptyWaiting' : 'orderTracking.dhl.emptyTied',
    );
  });

  protected readonly cards = computed(() =>
    this.parcels.visibleItems().map((parcel) => ({
      parcel,
      amount: this.money(parcel.doorAmount),
      meta: [
        parcel.city,
        formatDate(parseDay(parcel.shippedOn), 'd MMM', this.locale),
        `…${parcel.trackingNumber.slice(-4)}`,
      ].join(' · '),
      waitNote: this.waitNoteOf(parcel),
      best: parcel.best
        ? {
            suggestion: parcel.best,
            title:
              parcel.best.orders.length > 1
                ? this.t('orderTracking.dhl.suggestionPair', { count: parcel.best.orders.length })
                : this.t('orderTracking.dhl.suggestion'),
            ...describeOrders(parcel.best.orders, this.t, this.money),
          }
        : null,
      orders: parcel.orderIds.map((id, index, all) => ({
        id,
        label:
          all.length > 1
            ? this.t('orderTracking.dhl.openOrderN', { n: index + 1 })
            : this.t('orderTracking.dhl.openOrder'),
      })),
    })),
  );

  /** Why a parcel waits, where the reason names an order: "#2822 siparişinin zaten bir kargosu var". */
  private waitNoteOf(parcel: DhlParcelListItemDto): string | null {
    switch (parcel.waitReason) {
      case 'OrderHasOtherNumber':
      case 'OrderHasParcel':
        return parcel.waitOrderNumber === null
          ? null
          : this.t(`orderTracking.dhl.wait.${parcel.waitReason}`, {
              number: parcel.waitOrderNumber,
            });
      case 'UntiedByHand':
        return this.t('orderTracking.dhl.wait.UntiedByHand');
      default:
        return null;
    }
  }

  // ── tying ────────────────────────────────────────────────────────────────

  /** The parcel whose best offer is being tied — its buttons wait, and no second tie starts beside it. */
  protected readonly tying = signal<number | null>(null);

  /** "Eşleştir" on a card: the parcel to the order(s) offered, as offered. */
  protected async tieBest(parcel: DhlParcelListItemDto): Promise<void> {
    const best = parcel.best;
    if (!best || this.tying() !== null) return;
    this.tying.set(parcel.id);
    try {
      await lastValueFrom(
        this.api.tieDhlParcel(parcel.id, {
          orderIds: best.orders.map((o) => o.id),
          takeDhlAmount: false,
        }),
      );
      this.toast.success(this.t('orderTracking.dhl.tiedToast'));
      this.readAgain();
    } catch {
      // Toasted by the interceptor: another person tied it, or an order took another parcel meanwhile.
    } finally {
      this.tying.set(null);
    }
  }

  protected readonly matching = signal<DhlParcelListItemDto | null>(null);
  protected readonly sheetOpen = signal(false);

  /** "Başka sipariş" / "Sipariş ara": the sheet over the page, on this parcel. */
  protected openSheet(parcel: DhlParcelListItemDto): void {
    this.matching.set(parcel);
    this.sheetOpen.set(true);
  }

  protected onTied(): void {
    this.readAgain();
  }
}
