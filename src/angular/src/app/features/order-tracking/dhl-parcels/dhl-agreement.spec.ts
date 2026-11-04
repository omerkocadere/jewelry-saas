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
  'orderTracking.dhl.rivals': '{{count}} more just as good',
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
  rivals: 0,
  ordersAmount: 1259,
  ...over,
});

async function render(suggestion: DhlSuggestionDto, doorAmount: number, rivalsNote = false) {
  TestBed.configureTestingModule({
    providers: [providePrimeNG({}), provideTranslocoTesting(translations)],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
  const fixture = TestBed.createComponent(DhlAgreement);
  fixture.componentRef.setInput('suggestion', suggestion);
  fixture.componentRef.setInput('doorAmount', doorAmount);
  fixture.componentRef.setInput('rivalsNote', rivalsNote);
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

  // Monday's and Tuesday's orders of one amount fit a parcel alike: the list says the offer it shows has a rival, and the
  // sheet, which lists them all, does not say it over each.
  it('says other offers are just as good only where asked, and only when there are', async () => {
    const withRival = offer({ rivals: 1 });

    const listed = await render(withRival, 1259, true);
    TestBed.resetTestingModule();
    const inSheet = await render(withRival, 1259, false);
    TestBed.resetTestingModule();
    const alone = await render(offer(), 1259, true);

    expect(listed.map((tag) => tag.text)).toContain('1 more just as good');
    expect(inSheet.map((tag) => tag.text)).not.toContain('1 more just as good');
    expect(alone).toHaveLength(3);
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
