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
import { InfiniteScroll, TableState } from '@core/ui';
import { SaleInvoiceChip } from '@shared/invoicing/sale-invoice-chip/sale-invoice-chip';
import { SaleInvoiceDialog } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-dialog';
import type { SaleInvoiceTarget } from '@shared/invoicing/sale-invoice-dialog/sale-invoice-target';
import { saleInvoiceMoves } from '@shared/invoicing/sale-invoice-moves';
import { SettlementPipe, settlementUnitOptions } from '@shared/money';
import { EmptyState, InfiniteScrollFooter } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Select } from 'primeng/select';

/** A movement with the fiş it came from, worked out once per fetch. */
interface EntryRow {
  readonly entry: CurrentAccountEntryDto;
  /** The fiş behind the movement — a sale left on account, or the correction its cancellation wrote. */
  readonly saleId: number | null;
  /** The fiş's invoice: what the ledger read, or what the dialog has since done to it. */
  readonly invoice: SaleInvoiceBadgeDto | null;
}

/** The fiş a movement was written by, or null for one typed by hand or left by a collection. */
const saleIdOf = (entry: CurrentAccountEntryDto): number | null =>
  entry.sourceKind === 'SaleDocument' ? entry.sourceId : null;

/**
 * The ledger behind a customer's balance — every movement, newest first.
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
    ButtonDirective,
    Select,
    InfiniteScroll,
    InfiniteScrollFooter,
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
  protected readonly t = injectT();

  readonly counterpartyId = input.required<number>();

  protected readonly unit = signal<SettlementUnit | null>(null);

  protected readonly unitOptions = computed(() => settlementUnitOptions(this.t));

  constructor() {
    this.entries.withInfiniteScroll().connectSource({
      criteria: computed(() => ({ counterpartyId: this.counterpartyId(), unit: this.unit() })),
      params: (c, page): GetEntriesParams => ({ ...page, Unit: c.unit }),
      fetch: (params) => this.api.getEntries(this.counterpartyId(), params),
    });
  }

  protected readonly rows = computed<EntryRow[]>(() =>
    this.entries.accumulatedItems().map((entry) => {
      const saleId = saleIdOf(entry);
      return {
        entry,
        saleId,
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

  /**
   * Positive means the customer owes more. Shown as a word beside the number, not only a colour —
   * colour alone never carries meaning, and this is the one figure that must not be misread.
   */
  protected directionLabel(amount: number): string {
    return this.t(amount > 0 ? 'currentAccount.debit' : 'currentAccount.credit');
  }

  protected amountClass(amount: number): string {
    return amount > 0 ? 'text-accent-error' : 'text-accent-success';
  }
}
