import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import type {
  ExportSalesParams,
  GetSalesParams,
  SaleDocumentListItemDto,
  SaleDocumentStatus,
} from '@core/api/models';
import { SalesService } from '@core/api/sales/sales.service';
import { injectT } from '@core/i18n';
import { InfiniteScroll, TableState } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { balanceToneClass, FineGramPipe, SettlementPipe } from '@shared/money';
import {
  EmptyState,
  ExportButton,
  GuideDrawer,
  InfiniteScrollFooter,
  PageHeader,
  timestampedFileName,
} from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { FloatLabel } from 'primeng/floatlabel';
import { IconField } from 'primeng/iconfield';
import { InputIcon } from 'primeng/inputicon';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { rangeOf, type DatePreset } from '../shared/date-presets';
import { readSale, type SaleDirection, type SaleReading } from './sale-reading';

/** The list's own extra window: not a period, and so not a member of {@link DatePreset}. */
type SalePreset = DatePreset | 'all';

/** A fiş with what the card leads with, worked out once per fetch. */
interface SaleRow {
  readonly sale: SaleDocumentListItemDto;
  readonly reading: SaleReading;

  /**
   * The fiş's money: the larger of what the drawer gave and what it took.
   *
   * <p>Equal sides on a fiş that closed, so this is simply the amount. On one that did not, it is
   * the value of the deal rather than the part of it that has been paid — the shortfall is stated
   * on its own, with a word, instead of hiding inside a pair of totals the reader has to subtract.</p>
   */
  readonly amount: number;
}

/**
 * The fiş list, newest first.
 *
 * <p>Cards at every width, like the drawer screen and for the same reason: a fiş line is a document
 * number, a name, a date and figures in different units. A table of that needs a column per unit
 * with nothing worth sorting in most of them.</p>
 *
 * <p><b>The card leads with metal, because the money cannot tell the two deals apart.</b> It used to
 * lead with the residual, which is zero on every fiş that closed — on a shop's ordinary day the
 * biggest number on every card was ₺0,00. Underneath it sat `itemsTotal / tendersTotal`, a pair that
 * is equal whenever the residual is zero, and equal on a ring sold for ₺42.000 and on a hurda bought
 * for ₺60.000 alike. Three figures, and not one of them said what had happened. `pureGoldIn −
 * pureGoldOut` does — see {@link readSale}.</p>
 *
 * <p><b>The residual keeps the colour and loses the pedestal.</b> It is the one thing on the card a
 * jeweler acts on, so it is drawn where a fiş left something open and nowhere else, with the word
 * beside it rather than a hue alone.</p>
 *
 * <p><b>A document has no type.</b> Satış, alım and karma were a label derived from the lines, and it
 * drove nothing: no drawer movement, no ledger entry, no total. What it did do was call the counter's
 * commonest deal — hurda in, nakit out — "karma", because the cash the shop hands over is an item
 * like any other. The direction icon says which way the goods went from the document's own
 * arithmetic, rather than from a stored guess about it.</p>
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
    DatePicker,
    FloatLabel,
    IconField,
    InputIcon,
    InputText,
    Select,
    SelectButton,
    Tag,
    ExportButton,
    EmptyState,
    PageHeader,
    InfiniteScroll,
    InfiniteScrollFooter,
    FineGramPipe,
    SettlementPipe,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './sale-list.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SaleList {
  private readonly api = inject(SalesService);
  protected readonly sales = inject(TableState<SaleDocumentListItemDto>);
  protected readonly t = injectT();

  // A factory, not a constant: `clear` hands its result straight to the model, and a shared object
  // would let one screen's cleared filters alias the next one's.
  private static defaults() {
    return {
      search: '',
      // Every fiş, not today's. The list is where a jeweler goes to find a document, and a screen
      // that opens on one day hides the history behind a filter nobody was told about.
      preset: 'all' as SalePreset,
      // Cancelled fişler are out by default. They are a correction, not business, and a list that
      // shows both by default reads as twice the day that happened.
      status: 'Completed' as SaleDocumentStatus | null,
      from: null as Date | null,
      to: null as Date | null,
    };
  }

  private readonly criteria = signal(SaleList.defaults());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.criteria);

  protected readonly statusOptions = computed(() =>
    (['Completed', 'Cancelled'] as const).map((value) => ({
      value,
      label: this.t(`sale.status.${value}`),
    })),
  );

  protected readonly presetOptions = computed(() =>
    (['all', 'today', 'week', 'month', 'custom'] as const).map((value) => ({
      value,
      label: this.t(`datePreset.${value}`),
    })),
  );

  protected readonly isCustom = computed(() => this.criteria().preset === 'custom');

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
    this.sales.withInfiniteScroll().connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(SaleList.defaults()),
      // One character matches most of the fiş numbers in a year. The state holds the last applied
      // filters until the second, rather than emptying the list on the way to a real term.
      minLength: 2,
      params: (f, page): GetSalesParams => ({
        ...page,
        SearchTerm: f.search,
        Status: f.status ?? undefined,
        ...SaleList.window(f.preset ?? 'all', f.from, f.to),
      }),
      fetch: (params) => this.api.getSales(params),
    });
  }

  /**
   * The rows as the card reads them.
   *
   * <p>Derived once per fetch rather than per row per change detection — {@link readSale} is cheap,
   * but a template calling it is a function call in a binding, which runs on every pass.</p>
   */
  protected readonly rows = computed<SaleRow[]>(() =>
    this.sales.accumulatedItems().map((sale) => ({
      sale,
      reading: readSale(sale.pureGoldIn, sale.pureGoldOut),
      amount: Math.max(sale.itemsTotal, sale.tendersTotal),
    })),
  );

  /**
   * What each direction is drawn as.
   *
   * <p>An icon and never a colour. Metal leaving is what a good selling day looks like, so green for
   * "in" and red for "out" would paint a shop's best week in warnings — the rule
   * <c>GoodsFlowDto.NetPureGold</c> already states on the backend: direction is not a verdict.</p>
   */
  private static readonly icons: Record<SaleDirection, string> = {
    in: 'pi-arrow-circle-down',
    out: 'pi-arrow-circle-up',
    even: 'pi-sync',
    cash: 'pi-money-bill',
  };

  protected icon(direction: SaleDirection): string {
    return SaleList.icons[direction];
  }

  /** Exactly what the filters select — the same criteria the list is reading. */
  protected readonly exportFn = () => {
    const f = this.criteria();

    return this.api.exportSales({
      SearchTerm: f.search || undefined,
      Status: f.status ?? undefined,
      ...SaleList.window(f.preset, f.from ?? undefined, f.to ?? undefined),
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
