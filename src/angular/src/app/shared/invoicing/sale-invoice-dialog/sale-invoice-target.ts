import type { SaleInvoiceBadgeDto } from '@core/api/models';

/** The fiş whose invoice the dialog is opened for, as the screen that opened it knows it. */
export interface SaleInvoiceTarget {
  readonly id: number;
  /** The fiş's number, for the dialog's heading — null from a screen that lists the fiş without it. */
  readonly documentNo: string | null;
  /** What that screen was told of the fiş's invoice: whether there is one to read, or one to issue. */
  readonly badge: SaleInvoiceBadgeDto;
}

/** The fiş's invoice moved — issued, refused, settled — and what its screens now show of it. */
export interface SaleInvoiceChange {
  readonly saleId: number;
  readonly badge: SaleInvoiceBadgeDto;
}
