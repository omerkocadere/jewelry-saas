import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryDto,
  GetEntriesParams,
  SaleInvoiceBadgeDto,
  SettlementUnit,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { SIGNAL_FORM } from '@shared/forms';
import { SaleInvoiceChip } from '@shared/invoicing/sale-invoice-chip/sale-invoice-chip';
import { SaleInvoiceDialog } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-dialog';
import type { SaleInvoiceTarget } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-target';
import { saleInvoiceMoves } from '@shared/invoicing/sale-invoice-moves';
import { balanceToneClass, SettlementPipe, settlementUnitOptions } from '@shared/money';
import { EmptyState, ExportButton, FilterPanel, LoadError } from '@shared/ui';
import { formatDay } from '@shared/utils/date-range';
import { DatePicker } from 'primeng/datepicker';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';

/** A movement with the fiş it came from, worked out once per fetch. */
interface EntryRow {
  readonly entry: CurrentAccountEntryDto;
  /** The fiş behind the movement — a sale left on account, or the correction its cancellation wrote. */
  readonly saleId: number | null;
  /**
   * Where the movement's number leads — the fiş or the mal alış it came from. Null for one typed at the
   * counter: it has no document, and the page the reader is on is already its place.
   */
  readonly route: readonly unknown[] | null;
  /** The fiş's invoice: what the ledger read, or what the dialog has since done to it. */
  readonly invoice: SaleInvoiceBadgeDto | null;
}

/** What the ledger is narrowed by. Every field is "no filter" when null. */
interface LedgerFilters {
  unit: SettlementUnit | null;
  /** The period, both ends optional: left empty the tab shows the whole history. */
  from: Date | null;
  to: Date | null;
}

const noFilters = (): LedgerFilters => ({ unit: null, from: null, to: null });

/** One page of one card's ledger: whose it is, and the question asked of it. */
interface LedgerRequest {
  readonly counterpartyId: number;
  readonly query: GetEntriesParams;
}

/** The fiş a movement was written by, or null for one typed by hand or left by a collection. */
const saleIdOf = (entry: CurrentAccountEntryDto): number | null =>
  entry.sourceKind === 'SaleDocument' ? entry.sourceId : null;

/** Where a movement's number leads, or null when it has no document of its own. */
const routeOf = (entry: CurrentAccountEntryDto): readonly unknown[] | null => {
  if (entry.sourceId === null) return null;
  if (entry.sourceKind === 'SaleDocument') return ['/sales', entry.sourceId];
  if (entry.sourceKind === 'StockPurchase') return ['/stock-purchases', entry.sourceId];
  return null;
};

/**
 * The ledger behind a customer's balance — every movement, newest first, in a paged `p-table`, one fact to
 * a column, scrolling inside its own box on a phone.
 *
 * A running list with one signed amount column, not the two-column borç/alacak of a statement: a
 * statement is a document handed to the customer and closes with an arithmetic check, this is the
 * tenant looking at what happened. The statement is this same list as a spreadsheet, downloaded from here.
 *
 * The unit filter defaults to "all", because a card is normally read as one history rather than one
 * register at a time — and mixing units is safe here precisely because each row prints its own.
 *
 * <p><b>The filters sit in the filter panel, like every list's</b> — the count, "clear" and refresh
 * come with it. The register stays in its bar, in reach while the panel is folded, because it is also
 * what the statement waits for; the period folds away with the panel.</p>
 *
 * <p><b>A movement a fiş left opens that fiş, and carries its invoice.</b> Only a fiş that left a debt
 * is on this list at all — one paid in full has no movement here, and is invoiced from the fiş list.</p>
 */
@Component({
  selector: 'app-counterparty-entries',
  imports: [
    EmptyState,
    DatePipe,
    RouterLink,
    DatePicker,
    ExportButton,
    FilterPanel,
    Select,
    LoadError,
    TableModule,
    TableStateDirective,
    SaleInvoiceChip,
    SaleInvoiceDialog,
    SettlementPipe,
    SIGNAL_FORM,
  ],
  providers: [TableState],
  templateUrl: './counterparty-entries.html',
})
export class CounterpartyEntries {
  private readonly api = inject(CurrentAccountsService);
  protected readonly entries = inject(TableState<CurrentAccountEntryDto>);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  readonly counterpartyId = input.required<number>();

  private readonly filters = signal<LedgerFilters>(noFilters());

  /** A filter form has no validators — the model *is* the criteria. */
  protected readonly filterForm = form(this.filters);

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  /** No register is picked: the list shows them all, and the statement has nothing to be a statement of. */
  protected readonly noUnit = computed(() => this.filters().unit === null);

  constructor() {
    this.entries.connectSource({
      criteria: this.filters,
      clear: () => this.filters.set(noFilters()),
      // Whose ledger it is travels in the request, beside the query: another card's id is another
      // question, asked at once and from page one, and it could not be told from this one's if it
      // were only read on the way out in `fetch`.
      params: (f, page): LedgerRequest => ({
        counterpartyId: this.counterpartyId(),
        query: {
          ...page,
          Unit: f.unit,
          From: formatDay(f.from),
          To: formatDay(f.to),
        },
      }),
      // Suppressed because the template renders the failure inline — otherwise one failed page
      // reaches the user twice.
      fetch: ({ counterpartyId, query }) =>
        this.api.getEntries(counterpartyId, query, suppressErrors()),
    });
  }

  /**
   * Reads the ledger again from its first page, filters kept — for the card around it, after it has
   * posted a movement: a request outside this list's own params, so nothing here would ask on its own.
   * The first page because that is where a new movement lands, newest first.
   */
  reload(): void {
    this.entries.reload();
  }

  protected readonly rows = computed<EntryRow[]>(() =>
    this.entries.items().map((entry) => {
      const saleId = saleIdOf(entry);
      return {
        entry,
        saleId,
        route: routeOf(entry),
        // Only the entry the server hung an invoice on carries one — the fiş's own debt, never the
        // correction beside it — so a move is laid over that entry and no other.
        invoice:
          saleId !== null && entry.invoice ? this.invoices.badgeOf(saleId, entry.invoice) : null,
      };
    }),
  );

  // ── a fiş's invoice ──────────────────────────────────────────────────────

  /**
   * What the dialog did to a fiş's invoice, laid over its entry without reading the ledger again. Only
   * the entry that carries the invoice reads it afresh — the correction beside it says nothing of it.
   */
  protected readonly invoices = saleInvoiceMoves(this.entries.page, (entry) =>
    entry.invoice ? saleIdOf(entry) : null,
  );

  /**
   * The fiş the one dialog is open for — named at the tap, and null while the dialog is shut. The
   * ledger does not know its number.
   */
  protected readonly invoiceFis = signal<SaleInvoiceTarget | null>(null);

  protected openInvoice({ saleId, invoice }: EntryRow): void {
    if (saleId === null || !invoice) return;

    this.invoiceFis.set({ id: saleId, documentNo: null, badge: invoice });
  }

  protected readonly balanceTone = balanceToneClass;

  /**
   * The cari ekstre, as the spreadsheet the customer is handed: one register and one period, devir and
   * kapanış included. A statement is one unit — mixing lira and grams is a column in no unit at all — so
   * it waits for the unit filter.
   *
   * <p><b>Only the days that were picked are sent.</b> An end left open is the server's to resolve:
   * with no start the sheet begins at the account's first movement and prints no devir row — there is
   * nothing before it to carry in — and with no finish it runs to the last one. A day made up here to
   * fill the gap would be printed on the customer's paper.</p>
   *
   * <p>Asked with what the boxes hold at the press, not with what the list was last asked with: the
   * button is pressed for the unit just picked, and must not hand over the one before it.</p>
   */
  protected readonly exportFn = () => {
    const { unit, from, to } = this.filters();

    return this.api.exportStatement(this.counterpartyId(), {
      Unit: unit!,
      From: formatDay(from),
      To: formatDay(to),
    });
  };

  /** The file's name: the period when it has a start, and the day it was downloaded for an open end. */
  protected readonly exportFileName = (): string => {
    const { from: start, to: end } = this.filters();
    const to = formatDay(end ?? new Date())!;
    const from = formatDay(start);

    return `${this.t('export.filePrefix.statement')}-${from ? `${from}_${to}` : to}.xlsx`;
  };
}
