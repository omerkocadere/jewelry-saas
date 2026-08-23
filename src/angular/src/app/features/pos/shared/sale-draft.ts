import { computed, signal } from '@angular/core';
import type {
  CommissionBearer,
  DisplayCurrency,
  Karat,
  SaleItemInput,
  SaleTenderInput,
  SettlementUnit,
  TenderKind,
  ValuableKind,
} from '@core/api/models';

/**
 * One line in the basket, plus the label the screen prints for it.
 *
 * The label is carried rather than derived on every render: naming a coin needs the catalog, and a
 * list that resolved it per row would flip from "unknown" to the real name as the catalog lands.
 */
export interface DraftItem extends SaleItemInput {
  readonly label: string;
}

export interface DraftTender extends SaleTenderInput {
  readonly label: string;
}

/**
 * The basket, while the seller is still filling it.
 *
 * <p>Lives on the phone, not on the server — that is why there is no draft document. Nothing is
 * written until "fişi tamamla", so a closed tab loses a basket rather than leaving a drawer movement
 * nobody can explain.</p>
 *
 * <p><b>The arithmetic mirrors the backend's `SaleTotals` exactly, including its sign.</b> Positive
 * means the customer owes. This is the number under the seller's thumb all the way through the sale,
 * so it has to be the same number the server will compute — a screen that disagreed with the fiş it
 * produced would be worse than one that showed nothing.</p>
 */
export class SaleDraft {
  readonly vaultId = signal<number | null>(null);
  readonly customerId = signal<number | null>(null);

  /**
   * The register the residual is left in — the document's money, or grams of fine gold.
   *
   * <p>Null means money. A jeweler says which out loud — "kalan 20 gram olsun" — because gold moves
   * and the choice decides which side of the counter that exposure lands on. It cannot be inferred
   * from the basket, so it is asked.</p>
   */
  readonly currentAccountUnit = signal<SettlementUnit | null>(null);
  readonly customerName = signal<string | null>(null);
  readonly currency = signal<DisplayCurrency>('TRY');
  readonly notes = signal('');

  readonly items = signal<DraftItem[]>([]);
  readonly tenders = signal<DraftTender[]>([]);

  readonly itemsTotal = computed(() => sum(this.items().map(lineTotal)));
  readonly tendersTotal = computed(() => sum(this.tenders().map(lineTotal)));

  /** Positive: the customer owes. Negative: the shop owes. Mirrors `SaleTotals`. */
  readonly currentAccountAmount = computed(() => round(this.itemsTotal() - this.tendersTotal()));

  readonly isSettled = computed(() => this.currentAccountAmount() === 0);

  readonly isEmpty = computed(() => this.items().length === 0 && this.tenders().length === 0);

  /**
   * Whether the basket may be completed.
   *
   * Mirrors the two refusals the backend would give, so the seller is stopped by a disabled button
   * rather than by a red toast after the tap: a document needs a drawer and something on it, and one
   * that does not settle needs a customer.
   */
  readonly canComplete = computed(
    () =>
      this.vaultId() !== null &&
      !this.isEmpty() &&
      (this.isSettled() || this.customerId() !== null),
  );

  addItem(item: DraftItem): void {
    this.items.update((lines) => [...lines, item]);
  }

  addTender(tender: DraftTender): void {
    this.tenders.update((lines) => [...lines, tender]);
  }

  removeItem(index: number): void {
    this.items.update((lines) => lines.filter((_, i) => i !== index));
  }

  removeTender(index: number): void {
    this.tenders.update((lines) => lines.filter((_, i) => i !== index));
  }

  /** True when this exact product is already in the basket — one row is one physical piece. */
  hasProduct(productId: number): boolean {
    return this.items().some((line) => line.productId === productId);
  }

  /** Clears everything but the drawer, which the seller keeps working out of. */
  reset(): void {
    this.customerId.set(null);
    this.customerName.set(null);
    this.currentAccountUnit.set(null);
    this.notes.set('');
    this.items.set([]);
    this.tenders.set([]);
  }
}

/** A product line is one piece; everything else multiplies out. */
function lineTotal(line: {
  productId?: number | null;
  quantity: number;
  unitPrice: number;
}): number {
  return round(line.productId != null ? line.unitPrice : line.unitPrice * line.quantity);
}

function sum(values: number[]): number {
  return round(values.reduce((total, value) => total + value, 0));
}

/**
 * Two decimals, away from zero — the same rule the backend rounds by.
 *
 * Without it a basket of three lines drifts by a kuruş against the fiş it produces, and the seller
 * watches "kalan 0,01" refuse to close a sale that is paid in full.
 */
function round(value: number): number {
  return Math.round((value + Number.EPSILON) * 100) / 100;
}

/** The card terms a tender line carries, grouped the way the backend groups them. */
export interface CardTerms {
  instalments: number | null;
  commissionRate: number | null;
  commissionBearer: CommissionBearer | null;
}

/** The parts of a valuable a line points at. */
export interface ValuablePick {
  kind: ValuableKind;
  currency: SettlementUnit | null;
  purity: Karat | null;
  goldCoinId: number | null;
}

/** The buttons the tender basket offers, in the order the jeweler listed them on the call. */
export const TENDER_ORDER: readonly TenderKind[] = [
  'ScrapGold',
  'GoldCoin',
  'GoldBar',
  'CreditCard',
  'BankTransfer',
  'Cash',
  'ScrapSilver',
] as const;

const TENDER_ICONS: Record<TenderKind, string> = {
  ScrapGold: 'pi-replay',
  GoldCoin: 'pi-circle-fill',
  GoldBar: 'pi-bookmark-fill',
  CreditCard: 'pi-credit-card',
  BankTransfer: 'pi-building-columns',
  Cash: 'pi-money-bill',
  ScrapSilver: 'pi-replay',
};

export function tenderIcon(kind: TenderKind): string {
  return TENDER_ICONS[kind];
}

/** The substance a tender is made of. Mirrors `TenderKindExtensions.ToValuableKind`. */
export function tenderValuableKind(kind: TenderKind): ValuableKind {
  switch (kind) {
    case 'ScrapGold':
      return 'ScrapGold';
    case 'GoldCoin':
      return 'GoldCoin';
    case 'GoldBar':
      return 'GoldBar';
    case 'ScrapSilver':
      return 'ScrapSilver';
    default:
      return 'Cash';
  }
}

/** True for the one tender that is split over months. */
export function allowsInstalments(kind: TenderKind): boolean {
  return kind === 'CreditCard';
}

/** True for the one tender that has to say which account it landed in. */
export function requiresBankAccount(kind: TenderKind): boolean {
  return kind === 'BankTransfer';
}
