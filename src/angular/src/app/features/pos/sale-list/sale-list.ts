import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form } from '@angular/forms/signals';
import { Router, RouterLink } from '@angular/router';
import type {
  ExportSalesParams,
  GetSalesParams,
  SaleDocumentListItemDto,
  SaleDocumentStatus,
  SaleInvoiceBadgeDto,
} from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { NavigationStore, SessionStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import {
  SaleInvoiceChip,
  showsSaleInvoice,
} from '@shared/invoicing/sale-invoice-chip/sale-invoice-chip';
import { SaleInvoiceDialog } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-dialog';
import type { SaleInvoiceTarget } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-target';
import { saleInvoiceMoves } from '@shared/invoicing/sale-invoice-moves';
import { balanceToneClass, SettlementPipe } from '@shared/money';
import {
  EmptyState,
  FilterPanel,
  GuideDrawer,
  InfiniteScrollFooter,
  PageHeader,
  ProfitAmounts,
  readDocumentEarning,
  timestampedFileName,
  type ShownEarning,
} from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { kindIcon } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import {
  datePresetLabel,
  datePresetOptions,
  rangeOf,
  type DatePreset,
} from '@shared/utils/date-presets';
import { badgeOf, type SaleBadge } from './sale-reading';

/** The list's own extra window: not a period, and so not a member of {@link DatePreset}. */
type SalePreset = DatePreset | 'all';

/** The fişler of one calendar day, in the order they arrived. */
interface DayGroup {
  readonly key: string;
  readonly date: Date;
  readonly rows: SaleRow[];
}

/** The icon, tint and words one badge is drawn with. */
interface BadgeStyle {
  readonly icon: string;
  readonly chip: string;
  readonly labelKey: string;
}

/** A fiş with what the card leads with, worked out once per fetch. */
interface SaleRow {
  readonly sale: SaleDocumentListItemDto;

  /** The badge's icon and tint, and the edge colour the fiş's verdict earned. */
  readonly style: BadgeStyle;
  readonly stripe: string;

  /** "Altın aldın" / "Altın verdin" / "Takas" / "Para" / "Gümüş fişi" — resolved here. */
  readonly badgeLabel: string;

  /**
   * The profit the card leads with — one figure per unit, or that it could not be worked out — or
   * null, when the card leads with the money instead: for a reader the server withheld it from, and
   * for a cancelled fiş, which earned nothing. See `readDocumentEarning`.
   *
   * <p>Straight off the payload rather than derived: the server withholds it, and a client-side
   * decision would leave the figure on the wire for anyone with a browser.</p>
   */
  readonly profit: ShownEarning | null;

  /**
   * The has altın rate the fiş was sealed at — only on a gold fiş, where it is the rate every figure
   * on the card was measured by. A silver fiş is measured by the silver rate and a watch by none, so
   * printing the gold one beside them dated nothing.
   */
  readonly rate: number | null;

  /**
   * The fiş's money: the larger of what the drawer gave and what it took.
   *
   * <p>Equal sides on a fiş that closed, so this is simply the amount. On one that did not, it is
   * the value of the deal rather than the part of it that has been paid — the shortfall is stated
   * on its own, with a word, instead of hiding inside a pair of totals the reader has to subtract.</p>
   */
  readonly amount: number;

  /**
   * The fiş's invoice — what the list read, or what the dialog has since done to it — and whether the card
   * makes room for it: its state for every reader, the offer to issue one only for whoever issues.
   */
  readonly invoice: SaleInvoiceBadgeDto | null;
  readonly showsInvoice: boolean;
}

/**
 * The fiş list, newest first.
 *
 * <p>Cards on a phone, a table on a desk — the viewport decides, like the counterparty list. A fiş
 * line is a document number, a name, a date and figures in different units, which a 375 px table
 * cannot hold; the desk table keeps one money column and states the profit and the open balance in
 * their own, each figure carrying its unit.</p>
 *
 * <p><b>The card leads with metal, because the money cannot tell the two deals apart.</b> It used to
 * lead with the residual, which is zero on every fiş that closed — on a shop's ordinary day the
 * biggest number on every card was ₺0,00. Underneath it sat `itemsTotal / tendersTotal`, a pair that
 * is equal whenever the residual is zero, and equal on a ring sold for ₺42.000 and on a hurda bought
 * for ₺60.000 alike. Three figures, and not one of them said what had happened. `pureGoldIn −
 * pureGoldOut` does — see {@link badgeOf}.</p>
 *
 * <p><b>The residual keeps the colour and loses the pedestal.</b> It is the one thing on the card a
 * jeweler acts on, so it is drawn where a fiş left something open and nowhere else, with the word
 * beside it rather than a hue alone.</p>
 *
 * <p><b>A document has no sale-or-purchase type.</b> Satış, alım and karma were a label derived from
 * the lines, and it drove nothing: no drawer movement, no ledger entry, no total. What it did do was
 * call the counter's commonest deal — hurda in, nakit out — "karma", because the cash the shop hands
 * over is an item like any other. The direction icon says which way the gold went from the
 * document's own arithmetic. A fiş's <i>kind</i> — gold, silver, fixed cost — is a different fact,
 * the unit its profit is in, and the chip names it wherever a gold direction would mean nothing.</p>
 *
 * <p>375 px first: search, then the period presets, then the rest. The two controls a jeweler reaches
 * for at the counter are the two that are always on screen.</p>
 */
@Component({
  selector: 'app-sale-list',
  imports: [
    GuideDrawer,
    DatePipe,
    RouterLink,
    Card,
    DatePicker,
    FloatLabel,
    IconField,
    InputIcon,
    InputText,
    Select,
    SelectButton,
    Tag,
    TableModule,
    TableStateDirective,
    FilterPanel,
    EmptyState,
    PageHeader,
    InfiniteScroll,
    InfiniteScrollFooter,
    ProfitAmounts,
    SaleInvoiceChip,
    SaleInvoiceDialog,
    SettlementPipe,
    SIGNAL_FORM,
    FormsModule,
  ],
  providers: [TableState],
  templateUrl: './sale-list.html',
})
export class SaleList {
  private readonly api = inject(SalesService);
  private readonly router = inject(Router);
  protected readonly session = inject(SessionStore);
  protected readonly nav = inject(NavigationStore);
  protected readonly sales = inject(TableState<SaleDocumentListItemDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one screen's cleared filters alias the next one's.
  private static defaults() {
    return {
      search: '',
      // Cancelled fişler are out by default. They are a correction, not business, and a list that
      // shows both by default reads as twice the day that happened.
      status: 'Completed' as SaleDocumentStatus | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(SaleList.defaults());

  /**
   * The period — the list's tab, not a filter: out of {@link criteria} so a tap asks at once, "clear"
   * leaves it and the badge does not count it. Every fiş, not today's: the list is where a jeweler goes
   * to find a document, and a screen that opens on one day hides the history behind a filter nobody
   * was told about.
   */
  protected readonly preset = signal<SalePreset>('all');

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly statusOptions = computed(() =>
    (['Completed', 'Cancelled'] as const).map((value) => ({
      value,
      label: this.t(`sale.status.${value}`),
    })),
  );

  protected readonly presetOptions = computed(() =>
    datePresetOptions(['all', 'today', 'week', 'month', 'custom'] as const, this.t),
  );

  protected readonly isCustom = computed(() => this.preset() === 'custom');

  /**
   * The period in words, beside the record count — the panel is folded by default and the presets live
   * inside it, so without this a list narrowed to "Bugün" gives no sign of why it is short. Nothing for
   * "Tümü": that is the list's own state, not a narrowing.
   */
  protected readonly periodSummary = computed(() =>
    this.preset() === 'all' ? undefined : datePresetLabel(this.preset(), this.t),
  );

  /**
   * The dates a preset resolves to, spelled as the endpoint takes them.
   *
   * <p>Static, and the export calls it too: a jeweler who filters a list and exports it must get the
   * rows they were looking at, and two spellings of "this month" is how that stops being true.</p>
   *
   * <p>"Custom" keeps its two dates raw rather than going through {@link rangeOf}, which needs both
   * ends. Here a missing end means no bound at all — picking a start and no finish asks for
   * everything since, which is what the two pickers have always done.</p>
   */
  private static window(
    preset: SalePreset,
    from: Date | undefined,
    to: Date | undefined,
  ): { From?: string; To?: string } {
    if (preset === 'all') return {};
    if (preset === 'custom') return { From: formatDay(from), To: formatDay(to) };

    const today = new Date();
    const range = rangeOf(preset, today, { from: from ?? today, to: to ?? today });

    return { From: formatDay(range.from), To: formatDay(range.to) };
  }

  constructor() {
    // Accumulate only on the phone: the cards scroll, the desk table pages.
    this.sales
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        criteria: this.criteria,
        clear: () => this.criteria.set(SaleList.defaults()),
        // One character matches most of the fiş numbers in a year. The state holds the last applied
        // filters until the second, rather than emptying the list on the way to a real term.
        minLength: 2,
        params: (f, page): GetSalesParams => ({
          ...page,
          SearchTerm: f.search,
          Status: f.status ?? undefined,
          ...SaleList.window(this.preset(), f.from, f.to),
        }),
        fetch: (params) => this.api.getSales(params),
      });
  }

  /**
   * The rows as the card reads them.
   *
   * <p>Derived once per fetch rather than per row per change detection — {@link badgeOf} is cheap,
   * but a template calling it is a function call in a binding, which runs on every pass.</p>
   */
  protected readonly rows = computed<SaleRow[]>(() => {
    const issues = this.session.canManageStore();

    return this.sales.visibleItems().map((sale) => {
      const style = SaleList.styles[badgeOf(sale)];
      const profit = readDocumentEarning(sale);
      const invoice = this.invoices.badgeOf(sale.id, sale.invoice);

      return {
        sale,
        amount: Math.max(sale.itemsTotal, sale.tendersTotal),
        style,
        stripe: SaleList.stripeOf(profit),
        badgeLabel: this.t(style.labelKey),
        profit,
        rate: sale.kind === 'Gold' ? sale.pureGoldRate : null,
        invoice,
        showsInvoice: showsSaleInvoice(invoice, issues),
      };
    });
  });

  /**
   * The phone's rows under their days, in the order they arrived — which is newest first, so a day is
   * a run and one pass is enough. The heading carries the whole date; the rows below it only the time.
   */
  protected readonly days = computed<DayGroup[]>(() => {
    const groups: DayGroup[] = [];

    for (const row of this.rows()) {
      const date = new Date(row.sale.occurredAt);
      const key = formatDay(date) ?? '';
      const last = groups.at(-1);

      if (last?.key === key) last.rows.push(row);
      else groups.push({ key, date, rows: [row] });
    }

    return groups;
  });

  // ── a fiş's invoice ──────────────────────────────────────────────────────

  /** What the dialog did to a fiş's invoice, laid over its card without reading the list again. */
  protected readonly invoices = saleInvoiceMoves(this.sales.page, (sale) => sale.id);

  protected readonly invoiceOpen = signal(false);

  /** The fiş the one dialog is opened for — handed over at the tap. */
  protected readonly invoiceFis = signal<SaleInvoiceTarget | null>(null);

  protected openSale(id: number): void {
    void this.router.navigate(['/sales', id]);
  }

  protected openInvoice({ sale, invoice }: SaleRow): void {
    if (!invoice) return;

    this.invoiceFis.set({ id: sale.id, documentNo: sale.documentNo, badge: invoice });
    this.invoiceOpen.set(true);
  }

  /**
   * The icon, tint and words each badge wears.
   *
   * <p><b>`category-*`, never `accent-*`.</b> Those are the palette for "one of many, no severity
   * meaning", which is what a direction is: a shop that sells gold runs "çıktı" every good day, so
   * green-in/red-out would paint its best week in warnings — the rule <c>GoodsFlowDto.Net</c>
   * already states on the backend. The green and red on this card belong to the stripe, which carries
   * the one thing that <i>is</i> a verdict.</p>
   *
   * <p>The word carries the meaning and the tint only repeats it. A bare arrow was on the card first
   * and nobody could say which way it pointed — up is equally "sold" and "went up".</p>
   */
  private static readonly styles: Record<SaleBadge, BadgeStyle> = {
    in: {
      icon: 'pi-arrow-down-left',
      chip: 'bg-category-teal-surface border-category-teal-surface-edge text-category-teal',
      labelKey: 'sale.direction.in',
    },
    out: {
      icon: 'pi-arrow-up-right',
      chip: 'bg-category-indigo-surface border-category-indigo-surface-edge text-category-indigo',
      labelKey: 'sale.direction.out',
    },
    even: {
      icon: 'pi-sync',
      chip: 'bg-category-cyan-surface border-category-cyan-surface-edge text-category-cyan',
      labelKey: 'sale.direction.even',
    },
    cash: {
      icon: 'pi-wallet',
      chip: 'bg-emphasis border-surface text-muted-color',
      labelKey: 'sale.direction.cash',
    },
    silver: {
      // The ingot every silver line wears in the POS, so the same metal reads the same everywhere.
      icon: kindIcon('SilverBar'),
      chip: 'bg-category-lime-surface border-category-lime-surface-edge text-category-lime',
      labelKey: 'sale.kind.Silver',
    },
    fixedCost: {
      icon: 'pi-clock',
      chip: 'bg-category-fuchsia-surface border-category-fuchsia-surface-edge text-category-fuchsia',
      labelKey: 'sale.kind.FixedCost',
    },
  };

  /**
   * The card's only colour, and it goes on the edge rather than on the figure.
   *
   * <p>A green 20px number on every row is a page that shouts every line equally. A 4px stripe is
   * findable while scanning and silent while reading, which is what the one thing on the card that is
   * a verdict deserves.</p>
   *
   * <p>Plain for a reader who may not see earnings: every one of their cards is uncoloured rather
   * than coded by something else, so nobody learns a colour that means two things. A fiş earning in
   * two units is red if either lost — a loss in one register is not paid for by a gain in another.
   * Plain, too, for a fiş whose profit could not be worked out, and for a cancelled one: there is no
   * verdict to give.</p>
   */
  private static stripeOf(profit: ShownEarning | null): string {
    if (profit?.state !== 'computed') return 'bg-emphasis';
    if (profit.profits.some((p) => p.amount < 0)) return 'bg-accent-error';

    return profit.profits.some((p) => p.amount > 0) ? 'bg-accent-success' : 'bg-emphasis';
  }

  /** Exactly what the filters select — the same criteria the list is reading. */
  protected readonly exportFn = () => {
    const f = this.criteria();

    return this.api.exportSales({
      SearchTerm: f.search || undefined,
      Status: f.status ?? undefined,
      ...SaleList.window(this.preset(), f.from ?? undefined, f.to ?? undefined),
    } satisfies ExportSalesParams);
  };

  /** A factory, not a computed: the stamp must be the moment of the click. */
  protected readonly exportFileName = timestampedFileName(this.t('export.filePrefix.sales'));

  /**
   * Red when the customer owes, green when the shop does.
   *
   * The ledger's own rule, shared with the customer screens rather than restated here — a fiş and
   * the balance it produces cannot be drawn in two different colours.
   */
  protected readonly balanceTone = balanceToneClass;
}
