import { linkedSignal, type Signal } from '@angular/core';
import type { SaleInvoiceBadgeDto } from '@core/api/models';
import type { SaleInvoiceChange } from './sale-invoice-dialog/sale-invoice-target';

/** A list's rows with what the invoice dialog did to them laid over what the list read. */
export interface SaleInvoiceMoves {
  /** The fiş's invoice as the list now shows it: what the dialog last said, else what the list read. */
  badgeOf(saleId: number, listed: SaleInvoiceBadgeDto | null): SaleInvoiceBadgeDto | null;
  /** The dialog moved a fiş's invoice. */
  record(change: SaleInvoiceChange): void;
}

/**
 * What the invoice dialog did to the fişler a list holds, laid over their rows — wherever the list keeps
 * them, a page the phone scrolled past included.
 *
 * <p>Reading the list again would do it too, and throw away the reader's place in an infinite scroll. So
 * the one row that moved is patched instead. An entry goes as soon as a page holding its fiş arrives: that
 * page read it afresh, and the server's word outranks ours.</p>
 *
 * @param page The list's last page — `TableState.page`.
 * @param saleIdOf The fiş a row is of, or null for a row that is of none.
 */
export function saleInvoiceMoves<TRow>(
  page: Signal<{ readonly items: readonly TRow[] } | undefined>,
  saleIdOf: (row: TRow) => number | null,
): SaleInvoiceMoves {
  const moves = linkedSignal<
    { readonly items: readonly TRow[] } | undefined,
    ReadonlyMap<number, SaleInvoiceBadgeDto>
  >({
    source: page,
    computation: (arrived, previous) => {
      const kept = new Map(previous?.value);
      for (const row of arrived?.items ?? []) {
        const saleId = saleIdOf(row);
        if (saleId !== null) kept.delete(saleId);
      }
      return kept;
    },
  });

  return {
    badgeOf: (saleId, listed) => moves().get(saleId) ?? listed,
    record: ({ saleId, badge }) => moves.update((held) => new Map(held).set(saleId, badge)),
  };
}
