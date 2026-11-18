import { formatDate, NgTemplateOutlet } from '@angular/common';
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
import { ActivatedRoute, Router } from '@angular/router';
import type {
  CarrierStep,
  DhlParcelListItemDto,
  DhlSuggestionDto,
  DhlUnreadRowDto,
  DhlUploadDto,
  GetDhlParcelsParams,
  PaginatedListOfDhlParcelListItemDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import {
  ConfirmDialogHelper,
  InfiniteScroll,
  runBusy,
  TableState,
  TableStateDirective,
  ToastHelper,
  ViewportFit,
  type Criteria,
} from '@core/ui';
import { heldValue, valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import {
  AppDialog,
  ColumnPicker,
  EmptyState,
  FilterPanel,
  InfiniteScrollFooter,
  injectColumnChoice,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { datePresetOptions } from '@shared/utils/date-presets';
import { parseDay } from '@shared/utils/date-range';
import { labelledOptions } from '@shared/utils/labelled-options';
import { format } from 'date-fns';
import type { SortMeta } from 'primeng/api';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import type { TagSeverity } from 'primeng/types/tag';
import { lastValueFrom, map, type Observable } from 'rxjs';
import { DatePresets } from '../date-presets';
import { DhlDoorGap } from '../dhl-door-gap';
import { OrderCountChip } from '../order-count-chip';
import {
  CARRIER_STEPS,
  CARRIER_TAG_PT,
  carrierSentence,
  carrierStepSeverity,
  carrierStepsLabel,
} from '../dhl-labels';
import { OrderDetail } from '../order-detail/order-detail';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { injectPlaceOptions } from '../place-options';
import { DhlAgreement } from './dhl-agreement';
import { DhlGuide } from './dhl-guide';
import { DhlMatchSheet } from './dhl-match-sheet';
import { injectMoney } from './dhl-orders';
import {
  DOOR_CHOICES,
  noParcelFilters,
  PARCEL_PERIODS,
  PARCEL_TABS,
  parcelQuery,
  parcelSelection,
  parcelsFromAddress,
  parcelsToAddress,
  WAIT_REASONS,
  type ParcelFilters,
  type ParcelPeriod,
  type ParcelTab,
} from './dhl-parcel-query';
import { DhlUploadJournal } from './dhl-upload-journal';
import { reportRange, uploadedAt } from './dhl-upload-text';

/** The desk table's columns that can be hidden, in its order; the waiting tab alone has "Neden bekliyor". */
const OPTIONAL_COLUMNS = ['trackingNumber', 'doorAmount', 'step', 'waitReason'] as const;
type OptionalColumn = (typeof OPTIONAL_COLUMNS)[number];

/** The desk table's columns that always show: the ship day, the recipient, the offer or the orders, the actions. */
const FIXED_COLUMN_COUNT = 4;

/**
 * What a phone sorts by — the desk's column heads as one choice, each the way it is read. The first is the list's own
 * order.
 */
const PHONE_SORTS = {
  shippedOnDesc: { field: 'shippedOn', order: -1 },
  shippedOnAsc: { field: 'shippedOn', order: 1 },
  recipientNameAsc: { field: 'recipientName', order: 1 },
  doorAmountDesc: { field: 'doorAmount', order: -1 },
} as const satisfies Record<string, SortMeta>;
type PhoneSort = keyof typeof PHONE_SORTS;
const PHONE_SORT_KEYS = Object.keys(PHONE_SORTS) as PhoneSort[];

/** Why a parcel waits, coloured by what it asks of the person: an untie or an order's clash needs a look. */
const WAIT_SEVERITY = {
  NoOrder: 'secondary',
  UntiedByHand: 'warn',
  OrderHasOtherNumber: 'warn',
  OrderHasParcel: 'warn',
  // A parcel set aside asks nothing: the person has decided.
  Dismissed: 'secondary',
} as const satisfies Record<NonNullable<DhlParcelListItemDto['waitReason']>, TagSeverity>;

/**
 * Whether one tap may tie a parcel to its best offer: only when the name agrees — the same words, or one's words among
 * the other's — and no other offer is exactly as good. Two orders of one customer, a Monday's and a Tuesday's of the
 * same amount, fit a parcel alike, and the one on top is no likelier than the other: the person picks it through
 * "Başka sipariş", as a near spelling or another name does, where they see the rest.
 */
export const tiesAtOnce = (best: DhlSuggestionDto | null): boolean =>
  (best?.name === 'Same' || best?.name === 'Partial') && best.rivals === 0;

/**
 * "Kargolar" — DHL's shipment report comes in here, and every parcel that could not find its order by itself waits here
 * for a person: no parcel that left may look unsent. A table like Siparişler on a desk, the order list's rows on a phone.
 *
 * <p><b>Over the table, what the last upload did:</b> when, who and the days its report covered, and, when it had any,
 * its rows before the cutoff. "DHL Excel yükle" is the page's main action, in its header.</p>
 *
 * <p><b>Three tabs</b>, each with the count of every upload's parcels, kept in the address with the filters: the
 * waiting parcels, each with the order(s) that suit it best (one tap ties them when the name agrees and no other
 * offer is as good, {@link tiesAtOnce}; "Başka sipariş" opens {@link DhlMatchSheet}), the tied ones with their orders and "Eşleşmeyi
 * kaldır", and the upload journal ({@link DhlUploadJournal}). An order opens over the page, in the order list's
 * drawer.</p>
 *
 * <p>The route opens only while the tenant's DHL switch is on (`dhlOnGuard`); the endpoints refuse it otherwise.</p>
 */
@Component({
  selector: 'app-dhl-parcels',
  imports: [
    AppDialog,
    ButtonDirective,
    Card,
    ColumnPicker,
    DatePicker,
    DatePresets,
    DhlAgreement,
    DhlDoorGap,
    DhlGuide,
    DhlMatchSheet,
    DhlUploadJournal,
    EmptyState,
    FilterPanel,
    FormsModule,
    IconField,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    NgTemplateOutlet,
    OrderCountChip,
    OrderDetail,
    PageHeader,
    SIGNAL_FORM,
    Select,
    SelectButton,
    TableModule,
    TableStateDirective,
    Tag,
    ToggleSwitch,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './dhl-parcels.html',
  host: { class: 'block' },
})
export class DhlParcels {
  /** The end of what the page draws: the desk table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly locale = inject(LOCALE_ID);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  private readonly money = injectMoney();
  protected readonly carrierStepSeverity = carrierStepSeverity;
  protected readonly carrierSentence = carrierSentence;
  protected readonly carrierTagPt = CARRIER_TAG_PT;
  /** A desk cell's short tag — "Sipariş bulunamadı" — on one line. */
  protected readonly nowrapTag = { root: { class: 'whitespace-nowrap' } } as const;
  protected readonly parcels = inject(
    TableState<DhlParcelListItemDto, PaginatedListOfDhlParcelListItemDto>,
  );

  private readonly setup = inject(OrderTrackingLookups).setup;
  /** The order drawer's stage picker and note boxes — the tenant's own. */
  protected readonly stages = computed(() => this.setup()?.stages ?? []);
  protected readonly noteChoices = computed(() => this.setup()?.choices);

  // ── the question, read from and written back to the address ──────────────

  private readonly start = parcelsFromAddress(this.route.snapshot.queryParamMap);

  /**
   * The tab — not a filter: it says which list this is, and clearing the filters keeps it. Read in the table's `params`,
   * so a switch asks the list again; the journal's tab asks the parcels nothing.
   */
  protected readonly tab = signal<ParcelTab>(this.start.tab);

  private readonly draft = signal<ParcelFilters>(this.start.filters);
  protected readonly filterForm = form(this.draft);

  constructor() {
    this.parcels
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        criteria: this.draft,
        clear: () => this.draft.set(noParcelFilters()),
        // The latest day and the most collected first; a name reads A to Z.
        descendingFirst: ['shippedOn', 'doorAmount'],
        params: (f, page): GetDhlParcelsParams | undefined => {
          const tab = this.tab();
          return tab === 'uploads' ? undefined : { ...page, ...parcelQuery(tab, f) };
        },
        // Suppressed: the page draws its own failure, with a retry.
        fetch: (params) => this.api.getDhlParcels(params, suppressErrors()),
      });

    // The address follows the tab and the filters, so Back from an order — or a link — opens the list as it was left.
    effect(() => {
      const queryParams = parcelsToAddress(
        this.tab(),
        this.parcels.appliedCriteria() as Criteria<ParcelFilters>,
      );
      void this.router.navigate([], { relativeTo: this.route, queryParams, replaceUrl: true });
    });
  }

  protected setTab(tab: ParcelTab): void {
    this.tab.set(tab);
  }

  protected readonly tabOptions = computed(() => {
    const counts = this.counts();
    const count = {
      waiting: counts?.waiting,
      tied: counts?.tied,
      dismissed: counts?.dismissed,
      uploads: counts?.uploads,
    };
    return PARCEL_TABS.map((tab) => {
      const name = this.t(`orderTracking.dhl.tab.${tab}`);
      return { label: count[tab] === undefined ? name : `${name} ${count[tab]}`, value: tab };
    });
  });

  // ── what the filters choose from ─────────────────────────────────────────

  protected readonly stepOptions = computed(() =>
    labelledOptions(this.t, CARRIER_STEPS, 'orderTracking.carrierStep'),
  );
  protected stepsLabel(steps: readonly CarrierStep[]): string {
    return carrierStepsLabel(this.t, steps);
  }
  protected readonly whyOptions = computed(() =>
    labelledOptions(this.t, WAIT_REASONS, 'orderTracking.dhl.why'),
  );
  protected readonly doorOptions = computed(() =>
    labelledOptions(this.t, DOOR_CHOICES, 'orderTracking.dhl.door'),
  );
  protected readonly periodOptions = computed(() =>
    datePresetOptions(['all', ...PARCEL_PERIODS] as const, this.t),
  );
  protected readonly cityOptions = injectPlaceOptions(() => this.draft().city).cities;

  /** "Tümü" is no period; leaving "Aralık" lets go of its two days — one write, so one request. */
  protected onPeriodChange(preset: ParcelPeriod | 'all'): void {
    this.draft.update((draft) => ({
      ...draft,
      period: preset === 'all' ? null : preset,
      from: preset === 'custom' ? draft.from : null,
      to: preset === 'custom' ? draft.to : null,
    }));
  }

  /** An unset switch is null, not false: the panel's badge counts every value that is not empty. */
  protected setGap(on: boolean): void {
    this.draft.update((draft) => ({ ...draft, gap: on ? true : null }));
  }

  /** The parcels the list shows, as the Excel — the tab and the filter, a row a parcel. */
  protected readonly exportFn = () => {
    const tab = this.tab();
    return this.api.exportDhlParcels({
      ...parcelQuery(tab === 'uploads' ? 'waiting' : tab, this.draft()),
      Format: 'Excel',
    });
  };
  protected readonly exportFileName = () => `kargolar-${format(new Date(), 'yyyy-MM-dd')}.xlsx`;

  // ── the tabs' counts and the last upload, over the list ──────────────────

  /**
   * The tenant's waiting and tied parcels and its uploads, read again with every reload of the list — an upload, a tie,
   * an untie, the panel's refresh — and held while the next is out, so the tabs' counts never blink.
   */
  private readonly countsResource = rxResource({
    params: () => ({ reload: this.parcels.reloads() }),
    stream: () => this.api.getDhlCounts(),
  });
  private readonly counts = heldValue(this.countsResource);

  /** The tied parcels with a door gap, counted over the whole tenant — the line over the Bağlı list. */
  protected readonly doorGaps = computed(() => this.counts()?.doorGaps ?? 0);

  /** The list shows the door gaps: their line is pressed. */
  protected readonly gapOn = computed(() => this.filterForm.gap().value() === true);

  /** The line over the list: the parcels with a door gap, alone — what its number counted; pressed again, let go of. */
  protected toggleGap(): void {
    this.draft.set({ ...noParcelFilters(), gap: this.gapOn() ? null : true });
  }

  /** The latest upload's summary; null before the first. An upload hands its own answer here. */
  private readonly lastUploadResource = rxResource({
    stream: () => this.api.getLastDhlUpload().pipe(map((upload) => upload || null)),
  });
  private readonly lastUpload = valueOr(this.lastUploadResource, null);

  /** The row over the tabs: the last upload's facts, or that there is none yet, and its rows left unprocessed. */
  protected readonly uploadLine = computed(() => {
    const last = this.lastUpload();
    return {
      facts: last ? this.lastFacts(last) : [],
      none: last ? null : this.t('orderTracking.dhl.chip.none'),
      skipped:
        last && last.skipped > 0
          ? this.t('orderTracking.dhl.chip.skipped', {
              count: last.skipped,
              day: formatDate(parseDay(last.lastRefusedShipDay), 'd MMM', this.locale),
            })
          : null,
    };
  });

  /**
   * "Son yükleme 3 Kas 18:21   Yükleyen Ünal   Rapor aralığı 1 Eki – 2 Kas" — each fact under its own name, side by side;
   * what is not known (who, the days the report covered) is left out.
   */
  private lastFacts(upload: DhlUploadDto): { label: string; value: string }[] {
    const range = reportRange(upload.rangeFrom, upload.rangeTo, this.locale);
    return [
      {
        label: this.t('orderTracking.dhl.last.at'),
        value: uploadedAt(upload.uploadedAt, this.locale),
      },
      upload.uploadedBy
        ? { label: this.t('orderTracking.dhl.last.by'), value: upload.uploadedBy }
        : null,
      range ? { label: this.t('orderTracking.dhl.last.range'), value: range } : null,
    ].filter((fact) => fact !== null);
  }

  // ── the upload ───────────────────────────────────────────────────────────

  protected readonly uploading = signal(false);
  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('fileInput');
  private readonly journal = viewChild(DhlUploadJournal);

  /** The rows the last file could not give as parcels — where, which and why — in a dialog of their own. */
  protected readonly unreadRows = signal<DhlUnreadRowDto[]>([]);
  protected readonly unreadOpen = signal(false);

  protected pickFile(): void {
    this.fileInput().nativeElement.click();
  }

  /**
   * The file picked: sent, its answer the last upload, and the counts, the list and the journal read again. A refusal —
   * not DHL's report, the switch turned off, another upload still running — is toasted by the global interceptor.
   */
  protected async onFile(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // so the same file can be picked again: a later export of the day keeps its name
    if (!file || this.uploading()) return;

    let answer: DhlUploadDto | undefined;
    await runBusy(
      this.uploading,
      async () => {
        answer = await lastValueFrom(this.api.importDhlExport({ file }));
        this.lastUploadResource.set(answer);
      },
      () => {
        if (!answer) return;
        this.toast.success(this.uploadedText(answer));
        this.unreadRows.set(answer.unreadRows);
        this.unreadOpen.set(answer.unreadRows.length > 0);
        this.readAgain();
        this.journal()?.reload();
      },
    );
  }

  /** "DHL Excel'i okundu: 264 satır · 100 güncellendi · 164 bekliyor" — the counts that are not nought. */
  private uploadedText(upload: DhlUploadDto): string {
    const counts = (['tied', 'updated', 'waiting', 'dismissed'] as const)
      .filter((key) => upload[key] > 0)
      .map((key) => this.t(`orderTracking.dhl.summary.${key}`, { count: upload[key] }));
    return [
      this.t('orderTracking.dhl.uploaded'),
      [this.t('orderTracking.dhl.summary.rows', { count: upload.rows }), ...counts].join(' · '),
    ].join(' ');
  }

  protected readonly unreadLines = computed(() =>
    this.unreadRows().map((row) => ({
      row: row.rowNumber ? this.t('orderTracking.dhl.unread.row', { row: row.rowNumber }) : '',
      number: row.trackingNumber,
      reason: row.reason ? this.t(`orderTracking.dhl.unread.${row.reason}`) : '',
    })),
  );

  // ── the list ─────────────────────────────────────────────────────────────

  /** The list from its first page — and with it the counts, which follow every reload. */
  private readAgain(): void {
    this.parcels.reload();
  }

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
    const empty = { waiting: 'Waiting', tied: 'Tied', dismissed: 'Dismissed', uploads: 'Tied' } as const;
    return this.t(`orderTracking.dhl.empty${empty[this.tab()]}`);
  });

  private readonly columnOptions = computed(() =>
    OPTIONAL_COLUMNS.map((key) => ({ key, label: this.t(`orderTracking.dhl.column.${key}`) })),
  );
  protected readonly columns = injectColumnChoice({
    storageKey: 'ks-dhl-parcel-cols',
    defaults: OPTIONAL_COLUMNS,
    options: this.columnOptions,
  });
  /** Whether the desk table draws an optional column — "Neden bekliyor" on the waiting tab only. */
  protected shows(column: OptionalColumn): boolean {
    return (
      this.columns.shown().has(column) && (column !== 'waitReason' || this.tab() === 'waiting')
    );
  }
  // The set-aside tab has no offer or orders column: its parcels are decided, and only the actions are left.
  protected readonly colspan = computed(
    () =>
      FIXED_COLUMN_COUNT -
      (this.tab() === 'dismissed' ? 1 : 0) +
      OPTIONAL_COLUMNS.filter((column) => this.shows(column)).length,
  );

  protected readonly phoneSortOptions = computed(() =>
    labelledOptions(this.t, PHONE_SORT_KEYS, 'orderTracking.dhl.sort'),
  );

  /** The phone's choice as the table holds it: no sort is the list's own, newest ship day first. */
  protected readonly phoneSort = computed(() => {
    const field = this.parcels.sortField() ?? 'shippedOn';
    const order = this.parcels.sortField() ? this.parcels.sortOrder() : -1;
    return PHONE_SORT_KEYS.find(
      (key) => PHONE_SORTS[key].field === field && PHONE_SORTS[key].order === order,
    );
  });

  /** Written to the table's sort as it stands, not through `onSort`, which turns a first pick round. */
  protected setPhoneSort(key: PhoneSort): void {
    const { field, order } = PHONE_SORTS[key];
    this.parcels.sortField.set(field);
    this.parcels.sortOrder.set(order);
  }

  /** The rows both layouts draw: the parcel, and what its cells say. */
  protected readonly rows = computed(() =>
    this.parcels.visibleItems().map((parcel) => ({
      parcel,
      amount: this.money(parcel.doorAmount),
      shipped: formatDate(parseDay(parcel.shippedOn), 'dd.MM.yyyy', this.locale),
      wait: parcel.waitReason
        ? {
            label: [
              this.t(`orderTracking.dhl.why.${parcel.waitReason}`),
              parcel.waitOrderNumber === null ? null : `#${parcel.waitOrderNumber}`,
            ]
              .filter(Boolean)
              .join(' '),
            severity: WAIT_SEVERITY[parcel.waitReason],
          }
        : null,
      best: parcel.best
        ? {
            suggestion: parcel.best,
            orders: parcel.best.orders,
            atOnce: tiesAtOnce(parcel.best),
          }
        : null,
    })),
  );

  // ── tying and untying ────────────────────────────────────────────────────

  /** The parcel whose best offer is being tied — its buttons wait, and no second tie starts beside it. */
  protected readonly tying = signal<number | null>(null);

  /** "Eşleştir": the parcel to the order(s) offered, as offered. */
  protected async tieBest(parcel: DhlParcelListItemDto): Promise<void> {
    const best = parcel.best;
    if (!tiesAtOnce(best) || !best || this.tying() !== null) return;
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

  /**
   * "Eşleşmeyi kaldır" on a tied parcel, asked first: it leaves its order(s), each back where it stood before it, and
   * waits — no later upload ties it again by itself.
   */
  protected untie(parcel: DhlParcelListItemDto): void {
    this.confirm.confirmRemove(() => this.api.untieDhlParcel(parcel.id), {
      header: this.t('orderTracking.dhl.untie'),
      message: this.t('orderTracking.dhl.untieMessage'),
      acceptLabel: this.t('orderTracking.dhl.untie'),
      successMessage: this.t('orderTracking.dhl.untied'),
      onSuccess: () => this.readAgain(),
    });
  }

  // ── setting parcels aside ────────────────────────────────────────────────

  /** What is being set aside or taken back — a parcel's id, or "all" — so no second act starts beside it. */
  protected readonly changing = signal<number | 'all' | null>(null);

  /** "Yok say" on one row: at once, nothing asked — a parcel set aside is taken back from its own tab as easily. */
  protected dismiss(parcel: DhlParcelListItemDto): Promise<void> {
    return this.change(
      parcel.id,
      () => this.api.dismissDhlParcels({ parcelIds: [parcel.id] }),
      'orderTracking.dhl.dismissedToast',
    );
  }

  /** "Geri al" on one row of the set-aside tab. */
  protected restore(parcel: DhlParcelListItemDto): Promise<void> {
    return this.change(
      parcel.id,
      () => this.api.restoreDhlParcels({ parcelIds: [parcel.id] }),
      'orderTracking.dhl.restoredToast',
    );
  }

  /**
   * "Hepsini yok say": everything the Bekleyen list shows, asked first with its count. What was confirmed is what happens:
   * the count goes with the request, and a list that changed meanwhile — an upload landed — is refused whole by the server.
   * The question is the list's applied one, never a box still being typed in.
   */
  protected async dismissAll(): Promise<void> {
    const count = this.parcels.totalCount();
    if (count === 0 || this.changing() !== null) return;
    const sure = await this.confirm.ask({
      header: this.t('orderTracking.dhl.dismissAllHeader'),
      message: this.t('orderTracking.dhl.dismissAllMessage', { count }),
      acceptLabel: this.t('orderTracking.dhl.dismissAllAccept', { count }),
    });
    if (!sure) return;
    const selection = parcelSelection('waiting', this.parcels.appliedCriteria() as Criteria<ParcelFilters>);
    await this.change(
      'all',
      () => this.api.dismissDhlParcels({ ...selection, expectedCount: count }),
      'orderTracking.dhl.dismissedToast',
    );
  }

  /** "Hepsini geri al": everything the set-aside list shows, asked first with its count, as {@link dismissAll}. */
  protected async restoreAll(): Promise<void> {
    const count = this.parcels.totalCount();
    if (count === 0 || this.changing() !== null) return;
    const sure = await this.confirm.ask({
      header: this.t('orderTracking.dhl.restoreAllHeader'),
      message: this.t('orderTracking.dhl.restoreAllMessage', { count }),
      acceptLabel: this.t('orderTracking.dhl.restoreAllAccept', { count }),
    });
    if (!sure) return;
    const selection = parcelSelection('dismissed', this.parcels.appliedCriteria() as Criteria<ParcelFilters>);
    await this.change(
      'all',
      () => this.api.restoreDhlParcels({ ...selection, expectedCount: count }),
      'orderTracking.dhl.restoredToast',
    );
  }

  /** One act at a time; its answer is how many parcels it changed. The list is read again after a refusal too. */
  private async change(
    who: number | 'all',
    send: () => Observable<number>,
    toastKey: string,
  ): Promise<void> {
    if (this.changing() !== null) return;
    this.changing.set(who);
    try {
      this.toast.success(this.t(toastKey, { count: await lastValueFrom(send()) }));
    } catch {
      // Toasted by the interceptor: the list changed while a person decided, or an upload still runs.
    } finally {
      this.changing.set(null);
      this.readAgain();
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

  // ── an order, over the page ──────────────────────────────────────────────

  protected readonly openOrderId = signal<number | null>(null);

  /** Something was saved in the drawer: the list and the counts are read again once it closes. */
  private orderChanged = false;

  protected openOrder(orderId: number): void {
    this.openOrderId.set(orderId);
  }

  protected onOrderChange(orderId: number | null): void {
    this.openOrderId.set(orderId);
    if (orderId === null && this.orderChanged) {
      this.orderChanged = false;
      this.readAgain();
    }
  }

  protected onOrderSaved(): void {
    this.orderChanged = true;
  }
}
