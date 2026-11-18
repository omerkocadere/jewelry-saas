import type { DhlSuggestedOrderDto, DhlSuggestionDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { describe, expect, it } from 'vitest';
import { offerCells } from './dhl-offer-cells';

const t: TranslateFn = (key, params) =>
  key === 'orderTracking.dhl.agree.amountNo'
    ? `${params?.['ours']} · DHL ${params?.['dhl']}`
    : key === 'orderTracking.dhl.transferLeft'
      ? `left ${params?.['amount']}`
      : key;
const money = (amount: number) => `₺${amount}`;

const order = (over: Partial<DhlSuggestedOrderDto> = {}): DhlSuggestedOrderDto => ({
  id: 1,
  number: 13,
  customerName: 'Merve İyitaşçılar',
  city: 'Konya',
  orderedOn: '2026-10-28',
  channel: 'WhatsApp',
  paymentMethod: 'CashOnDelivery',
  expectedDoorAmount: 1259,
  total: 1259,
  shippedByHand: false,
  ...over,
});

const offer = (over: Partial<DhlSuggestionDto> = {}): DhlSuggestionDto => ({
  orders: [order()],
  name: 'Same',
  cityAgrees: true,
  amountAgrees: true,
  rivals: 0,
  ordersAmount: 1259,
  ...over,
});

describe('offerCells', () => {
  it('gives the name, the province and the amount a cell each, ticked when all agree', () => {
    const { name, city, amount } = offerCells(offer(), 1259, t, money);

    expect([name.text, city.text, amount.text]).toEqual(['Merve İyitaşçılar', 'Konya', '₺1259']);
    expect([name, city, amount].map((cell) => cell.severity)).toEqual([
      'success',
      'success',
      'success',
    ]);
    expect([name, city, amount].map((cell) => cell.icon)).toEqual([
      'pi pi-check',
      'pi pi-check',
      'pi pi-check',
    ]);
    expect(name.hint).toBe('orderTracking.dhl.agree.field.name: orderTracking.dhl.agree.name.Same');
  });

  it('crosses what differs, dashes a name that is partly the same, and names DHL’s figure', () => {
    const { name, city, amount } = offerCells(
      offer({ name: 'Near', cityAgrees: false, amountAgrees: false }),
      0,
      t,
      money,
    );

    expect([name.severity, name.icon]).toEqual(['warn', 'pi pi-minus']);
    expect([city.severity, city.icon]).toEqual(['danger', 'pi pi-times']);
    expect([amount.severity, amount.icon, amount.text]).toEqual([
      'danger',
      'pi pi-times',
      '₺1259 · DHL ₺0',
    ]);
  });

  it('adds one customer’s orders in one box up to their sum', () => {
    const { amount } = offerCells(
      offer({
        orders: [
          order({ id: 1, expectedDoorAmount: 1500, total: 1500 }),
          order({ id: 2, expectedDoorAmount: 1500, total: 1500 }),
        ],
        ordersAmount: 3000,
      }),
      3000,
      t,
      money,
    );

    expect(amount.text).toBe('₺1500 + ₺1500 = ₺3000');
  });

  it('says a bank-transfer order’s figure is what is left', () => {
    const { amount } = offerCells(
      offer({
        orders: [order({ paymentMethod: 'BankTransfer', expectedDoorAmount: 0 })],
        ordersAmount: 0,
      }),
      0,
      t,
      money,
    );

    expect(amount.text).toBe('left ₺0');
  });
});
