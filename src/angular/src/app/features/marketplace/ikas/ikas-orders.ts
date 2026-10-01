import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength } from '@angular/forms/signals';
import { MarketplaceIkasService } from '@core/api/marketplace-ikas/marketplace-ikas.service';
import type { GetIkasOrdersParams, IkasOrderListItemDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { InfiniteScroll, TableState, type Criteria } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { datePresetOptions, rangeOf, type DatePreset } from '@shared/utils/date-presets';
import { formatDay } from '@shared/utils/date-range';
import { addDays } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { IkasConnectDialog } from './ikas-connect-dialog/ikas-connect-dialog';
import {
  IKAS_PACKAGE_STATUSES,
  packageStatusTag,
  paymentStatusTag,
  type IkasTag,
} from './ikas-labels';
import { IkasOrderDrawer } from './ikas-order-drawer/ikas-order-drawer';
import { ikasProblem, ikasProblemMessage, RECONNECT_CODES } from './ikas-problem';

/** The picked window and filters, as the form holds them. */
interface Draft {
  preset: DatePreset;
  from: Date | null;
  to: Date | null;
  packageStatus: string | null;
  search: string;
}

/** A question for ikas, spelled as the endpoint takes it — without its page. */
type Question = Omit<GetIkasOrdersParams, 'PageNumber' | 'PageSize' | 'OrderBy'>;

/** An order with its two tags worked out once per fetch, not once per change detection. */
interface OrderRow {
  readonly order: IkasOrderListItemDto;
  readonly packageTag: IkasTag | null;
  readonly paymentTag: IkasTag | null;
}

/**
 * The shop's ikas orders, read live from ikas — nothing about them is stored here.
 *
 * <p><b>The filters apply as they change</b>, like every other list here — through `TableState`'s
 * debounce, so a typed order number is one question and not one per key. That keeps a person far below
 * ikas's 50 calls per 10 seconds, and an empty answer is a success, not one of the failures ikas counts
 * before blocking an app. A hand-picked range is asked only once both ends are in; until then the list
 * keeps its last answer. The data is live, so "Yenile" asks the same question again.</p>
 *
 * <p>Cards at every width, 375 px first: an order is a number, a moment, a name, a total and two
 * states, which is a card's worth, and a table of it would scroll sideways on the phone it is read
 * on.</p>
 *
 * <p>The screens around the list — not connected, connected but refused — say what to do next in the
 * reader's role: the owner connects, everyone else is told who can.</p>
 */
@Component({
  selector: 'app-ikas-orders',
  imports: [
    ButtonDirective,
    CurrencyPipe,
    DatePicker,
    DatePipe,
    EmptyState,
    FloatLabel,
    IconField,
    IkasConnectDialog,
    IkasOrderDrawer,
    InfiniteScroll,
    InfiniteScrollFooter,
    InputIcon,
    InputText,
    LoadError,
    Message,
    PageHeader,
    Select,
    SelectButton,
    SIGNAL_FORM,
    Tag,
  ],
  providers: [TableState],
  templateUrl: './ikas-orders.html',
})
export class IkasOrders {
  private readonly api = inject(MarketplaceIkasService);
  protected readonly orders = inject(TableState<IkasOrderListItemDto>);
  protected readonly t = injectT();

  /** Only the owner connects the store — the endpoint's policy; this decides which button is drawn. */
  protected readonly isOwner = inject(SessionStore).isTenantAdmin;

  // ── the connection ───────────────────────────────────────────────────────

  /** Suppressed: a failure here is drawn as the page's own load error, with its retry. */
  private readonly connectionResource = rxResource({
    stream: () => this.api.getIkasConnection(suppressErrors()),
  });

  protected readonly connection = computed(() =>
    this.connectionResource.hasValue() ? this.connectionResource.value() : null,
  );
  protected readonly connectionLoading = this.connectionResource.isLoading;
  protected readonly connectionFailed = computed(() => !!this.connectionResource.error());

  /**
   * The stored credentials cannot be used: this server cannot read them, or ikas has stopped
   * accepting them. The second is only learned by asking ikas, so it arrives as the list's error.
   */
  protected readonly needsReconnect = computed(
    () =>
      !!this.connection()?.requiresReconnect ||
      RECONNECT_CODES.has(ikasProblem(this.orders.error())?.code ?? ''),
  );

  protected readonly ready = computed(
    () => !!this.connection()?.isConnected && !this.connection()?.requiresReconnect,
  );

  protected readonly connectOpen = signal(false);

  // ── the question ─────────────────────────────────────────────────────────

  private static defaults(): Draft {
    // The last three days: the orders still being packed, and the ones a customer is calling about.
    return { preset: 'last3Days', from: null, to: null, packageStatus: null, search: '' };
  }

  private readonly draft = signal(IkasOrders.defaults());

  /**
   * What the list asks: the form, once it is a question. Choosing "Aralık" with no dates yet, or with
   * the first only, leaves the last question standing — asking ikas for half a range would be a 400,
   * and emptying the list while the second date is picked would only make the reader wait twice.
   */
  private readonly criteria = linkedSignal<Draft, Draft>({
    source: this.draft,
    computation: (draft, previous) =>
      IkasOrders.isComplete(draft) || !previous ? draft : previous.value,
  });

  /**
   * The day the presets count back from. A signal, so "Yenile" on a page left open overnight asks for
   * the new day's orders instead of yesterday's window.
   */
  private readonly today = signal(new Date());

  protected readonly filterForm = form(
    this.draft,
    // The server's `SearchTerm` limit, held here so the box stops at it instead of a 400.
    (path) => maxLength(path.search, 100),
  );

  protected readonly presetOptions = computed(() =>
    datePresetOptions(['today', 'last3Days', 'week', 'month', 'custom'] as const, this.t),
  );

  protected readonly statusOptions = computed(() =>
    IKAS_PACKAGE_STATUSES.map((value) => ({
      value,
      label: this.t(`marketplace.ikas.packageStatus.${value}`),
    })),
  );

  protected readonly isCustom = computed(() => this.draft().preset === 'custom');

  /**
   * The last day the "to" picker offers: 365 days on from the first, which is the server's limit
   * (`GetIkasOrdersQueryValidator.MaxDays` — the range must span fewer than 366). Picked out of reach
   * rather than refused after the fact.
   */
  protected readonly lastPickable = computed(() => {
    const from = this.draft().from;
    return from ? addDays(from, 365) : null;
  });

  /** A hand-picked window needs both ends, in order, before it is a question. */
  private static isComplete({ preset, from, to }: Draft): boolean {
    return preset !== 'custom' || (!!from && !!to && to >= from);
  }

  /** The two ends of a window, as `yyyy-MM-dd` — the shop's calendar days, which the server anchors. */
  private static questionOf(f: Criteria<Draft>, today: Date): Question {
    const range = rangeOf(f.preset ?? 'last3Days', today, {
      from: f.from ?? today,
      to: f.to ?? today,
    });

    return {
      From: formatDay(range.from),
      To: formatDay(range.to),
      PackageStatus: f.packageStatus,
      SearchTerm: f.search?.trim() || undefined,
    };
  }

  // ── the list ─────────────────────────────────────────────────────────────

  constructor() {
    this.orders
      .withInfiniteScroll()
      .withPageSize(20)
      .connectSource({
        criteria: this.criteria,
        // An order number is four digits; one is a question about most of the shop's orders.
        minLength: 2,
        params: (f, page): GetIkasOrdersParams | undefined =>
          this.ready() ? { ...page, ...IkasOrders.questionOf(f, this.today()) } : undefined,
        // Suppressed: the list draws its own failure — a reconnect panel or a load error with a retry.
        fetch: (params) => this.api.getIkasOrders(params, suppressErrors()),
      });
  }

  protected readonly rows = computed<OrderRow[]>(() =>
    this.orders.accumulatedItems().map((order) => ({
      order,
      packageTag: packageStatusTag(order.packageStatus, this.t),
      paymentTag: paymentStatusTag(order.paymentStatus, this.t),
    })),
  );

  /** A first page that failed for a reason other than the credentials — those get their own panel. */
  protected readonly listFailure = computed(() =>
    this.orders.status() === 'error' && !this.orders.loadMoreError() && !this.needsReconnect()
      ? ikasProblemMessage(this.orders.error(), this.t('marketplace.ikas.loadFailed'))
      : null,
  );

  /** The order open in the drawer. */
  protected readonly openOrderId = signal<string | null>(null);

  /** The same question, asked again — and for today, should the page have stayed open past midnight. */
  protected refresh(): void {
    this.today.set(new Date());
    this.orders.reload();
  }

  protected retryConnection(): void {
    this.connectionResource.reload();
  }

  /**
   * Read the connection again; the list follows it. A replaced connection is ready already, so the
   * list is asked again at once, with it. A new one is asked the moment it reads as ready, and a
   * forgotten one must not be asked at all — it would only come back "not connected".
   */
  protected connectionChanged(change: 'connected' | 'disconnected'): void {
    this.connectionResource.reload();
    if (change === 'connected' && this.ready()) this.orders.reload();
  }
}
