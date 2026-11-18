import { formatCurrency } from '@angular/common';
import { inject, LOCALE_ID } from '@angular/core';
import type { DhlSuggestedOrderDto, OrderPaymentMethod } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';

/**
 * What DHL is to collect at the door for an order, as the server reads it (`TrackedOrder.ExpectedDoorAmountOf`): the
 * whole total of a cash or card-at-the-door order, what is left of a bank-transfer one, nothing of one paid by card
 * ahead. Null when the order does not say how it is paid, or says "other" — and for a bank-transfer order with no
 * remainder (a web order, which has none).
 */
export function expectedDoorAmountOf(
  method: OrderPaymentMethod | null,
  total: number,
  remaining: number | null,
): number | null {
  switch (method) {
    case 'CashOnDelivery':
    case 'CardOnDelivery':
      return total;
    case 'BankTransfer':
      return remaining;
    case 'CreditCard':
      return 0;
    default:
      return null;
  }
}

/**
 * The figure an order stands for beside DHL's: what it expects at the door, else its total — the one the server sums
 * when it weighs an offer (`DhlMatching.AmountOf`), so the sheet's sum and the server's never disagree.
 */
export const doorOf = (order: DhlSuggestedOrderDto): number =>
  order.expectedDoorAmount ?? order.total;

/** Money as the panel's reports write it: lira, kuruş only when there are any. */
export function injectMoney(): (amount: number) => string {
  const locale = inject(LOCALE_ID);
  return (amount) => formatCurrency(amount, locale, '₺', 'TRY', '1.0-2');
}

/**
 * One order's figure for a reader: a bank-transfer order says it is the remainder ("Havale, kalan 0 ₺") — a 0 there
 * is the customer having paid it all, not a free order — and any other its door figure.
 */
export function orderAmountText(
  order: DhlSuggestedOrderDto,
  t: TranslateFn,
  money: (amount: number) => string,
): string {
  return order.paymentMethod === 'BankTransfer' && order.expectedDoorAmount !== null
    ? t('orderTracking.dhl.transferLeft', { amount: money(order.expectedDoorAmount) })
    : money(doorOf(order));
}

/**
 * A customer's name as the automatic match reads it (the server's `DhlMatching.NameKey`): marks dropped (ş → s, İ → I),
 * ı → i, lower case, and the words in any order — so "Aslı Yılmaz" and "YILMAZ ASLI" are one customer.
 */
const nameKey = (name: string): string =>
  name
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replace(/ı/g, 'i')
    .toLowerCase()
    .split(/[^\p{L}\p{N}]+/u)
    .filter(Boolean)
    .sort()
    .join(' ');

/** The customers the orders are for, each once, by the name as the first of their orders spells it. */
export function customerNamesOf(orders: readonly DhlSuggestedOrderDto[]): string[] {
  const byKey = new Map<string, string>();
  for (const order of orders) {
    const key = nameKey(order.customerName);
    if (!byKey.has(key)) byKey.set(key, order.customerName);
  }
  return [...byKey.values()];
}

/** An offer of one order, or of one customer's several sent in one box, by its numbers: "#2841 + #2856". */
export const numbersOf = (orders: readonly DhlSuggestedOrderDto[]): string =>
  orders.map((o) => `#${o.number}`).join(' + ');
