import { TestBed } from '@angular/core/testing';
import type { DhlSuggestedOrderDto, DhlSuggestionDto } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { DhlAgreement } from './dhl-agreement';

const translations = {
  'orderTracking.dhl.agree.field.name': 'Name',
  'orderTracking.dhl.agree.field.city': 'Province',
  'orderTracking.dhl.agree.field.amount': 'Amount',
  'orderTracking.dhl.agree.name.Same': 'Same',
  'orderTracking.dhl.agree.name.Partial': 'Partly the same',
  'orderTracking.dhl.agree.name.Near': 'Similar spelling',
  'orderTracking.dhl.agree.name.Different': 'Different',
  'orderTracking.dhl.agree.same': 'Same',
  'orderTracking.dhl.agree.different': 'Different',
  'orderTracking.dhl.agree.amountNo': '{{ours}} · DHL {{dhl}}',
  'orderTracking.dhl.transferLeft': 'Transfer, {{amount}} left',
};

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
  ordersAmount: 1259,
  ...over,
});

async function render(suggestion: DhlSuggestionDto, doorAmount: number) {
  TestBed.configureTestingModule({
    providers: [providePrimeNG({}), provideTranslocoTesting(translations)],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlAgreement);
  fixture.componentRef.setInput('suggestion', suggestion);
  fixture.componentRef.setInput('doorAmount', doorAmount);
  fixture.detectChanges();
  const host = fixture.nativeElement as HTMLElement;
  // One tag a rule — name, province, amount — each with what the order says and, as its tooltip, what that reads as.
  return [...host.querySelectorAll('p-tag')].map((tag) => ({
    text: tag.textContent?.replace(/\s+/g, ' ').trim(),
    hint: tag.getAttribute('title'),
    icon: tag.querySelector('[class*="pi-"]')?.className,
  }));
}

describe('DhlAgreement', () => {
  it('draws a tag to the name, the province and the amount, in that order, each with what the order says', async () => {
    const tags = await render(offer(), 1259);

    expect(tags.map((tag) => tag.text)).toEqual(['Merve İyitaşçılar', 'Konya', '₺1,259']);
    expect(tags.map((tag) => tag.hint)).toEqual(['Name: Same', 'Province: Same', 'Amount: Same']);
    expect(tags.every((tag) => tag.icon?.includes('pi-check'))).toBe(true);
  });

  it('marks what differs with a cross, some of a name with a dash, and names DHL’s figure', async () => {
    const tags = await render(offer({ name: 'Near', cityAgrees: false, amountAgrees: false }), 0);

    expect(tags[0]).toMatchObject({ hint: 'Name: Similar spelling' });
    expect(tags[0]!.icon).toContain('pi-minus');
    expect(tags[1]!.icon).toContain('pi-times');
    expect(tags[2]).toMatchObject({ text: '₺1,259 · DHL ₺0', hint: 'Amount: Different' });
    expect(tags[2]!.icon).toContain('pi-times');
  });

  it('adds the amounts of one customer’s orders in one box up to their sum', async () => {
    const tags = await render(
      offer({
        orders: [
          order({ id: 1, number: 1, expectedDoorAmount: 1500, total: 1500 }),
          order({ id: 2, number: 2, expectedDoorAmount: 1500, total: 1500 }),
        ],
        ordersAmount: 3000,
      }),
      3000,
    );

    expect(tags[2]!.text).toBe('₺1,500 + ₺1,500 = ₺3,000');
  });

  it('says a bank-transfer order’s figure is what is left, so a 0 is not read as a free order', async () => {
    const tags = await render(
      offer({
        orders: [order({ paymentMethod: 'BankTransfer', expectedDoorAmount: 0 })],
        ordersAmount: 0,
      }),
      0,
    );

    expect(tags[2]!.text).toBe('Transfer, ₺0 left');
  });
});
