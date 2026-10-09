import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  CurrentAccountEntryDto,
  GetEntriesParams,
  SaleInvoiceBadgeDto,
  SettlementUnit,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { TableState, TableStateDirective } from '@core/ui';
import { SaleInvoiceChip } from '@shared/invoicing/sale-invoice-chip/sale-invoice-chip';
import { SaleInvoiceDialog } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-dialog';
import type { SaleInvoiceTarget } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-target';
import { saleInvoiceMoves } from '@shared/invoicing/sale-invoice-moves';
import { balanceToneClass, SettlementPipe, settlementUnitOptions } from '@shared/money';
import { EmptyState, ExportButton, LoadError } from '@shared/ui';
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
 * shop looking at what happened. The statement is its own screen, linked from here.
 *
 * The unit filter defaults to "all", because a card is normally read as one history rather than one
 * register at a time — and mixing units is safe here precisely because each row prints its own.
 *
 * <p><b>A movement a fiş left opens that fiş, and carries its invoice.</b> Only a fiş that left a debt
 * is on this list at all — one paid in full has no movement here, and is invoiced from the fiş list.</p>
 */
@Component({
  selector: 'app-counterparty-entries',
  imports: [
    EmptyState,
    DatePipe,
    FormsModule,
    RouterLink,
    DatePicker,
    ExportButton,
    Select,
    LoadError,
    TableModule,
    TableStateDirective,
    SaleInvoiceChip,
    SaleInvoiceDialog,
    SettlementPipe,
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

  protected readonly unit = signal<SettlementUnit | null>(null);

  /** The period, both ends optional: left empty the tab shows the whole history. */
  protected readonly from = signal<Date | null>(null);
  protected readonly to = signal<Date | null>(null);

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  constructor() {
    this.entries.connectSource({
      criteria: computed(() => ({
        counterpartyId: this.counterpartyId(),
        unit: this.unit(),
        from: this.from(),
        to: this.to(),
      })),
      params: (c, page): GetEntriesParams => ({
        ...page,
        Unit: c.unit,
        From: formatDay(c.from),
        To: formatDay(c.to),
      }),
      fetch: (params) => this.api.getEntries(this.counterpartyId(), params),
    });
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

  protected readonly invoiceOpen = signal(false);

  /** The fiş the one dialog is opened for — handed over at the tap. The ledger does not know its number. */
  protected readonly invoiceFis = signal<SaleInvoiceTarget | null>(null);

  protected openInvoice({ saleId, invoice }: EntryRow): void {
    if (saleId === null || !invoice) return;

    this.invoiceFis.set({ id: saleId, documentNo: null, badge: invoice });
    this.invoiceOpen.set(true);
  }

  protected readonly balanceTone = balanceToneClass;

  /**
   * The cari ekstre, as the spreadsheet the customer is handed: one register and one period, devir and
   * kapanış included. A statement is one unit — mixing lira and grams is a column in no unit at all — so
   * it waits for the unit filter; an open period starts at the beginning of the books.
   */
  protected readonly exportFn = () =>
    this.api.exportStatement(this.counterpartyId(), {
      Unit: this.unit()!,
      From: formatDay(this.from()) ?? '2000-01-01',
      To: formatDay(this.to()) ?? formatDay(new Date())!,
    });

  protected readonly exportFileName = (): string => {
    const to = formatDay(this.to() ?? new Date())!;
    const from = formatDay(this.from());

    return `${this.t('export.filePrefix.statement')}-${from ? `${from}_${to}` : to}.xlsx`;
  };
}
