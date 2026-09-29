import { TestBed } from '@angular/core/testing';
import type { PriceScreenDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { describe, expect, it } from 'vitest';
import { TvBoard } from './tv-board';

const board: PriceScreenDto = {
  tenantName: 'Goldman',
  storeName: 'Avcılar',
  logoUrl: null,
  theme: 'Dark',
  announcement: null,
  quoteCurrency: 'TRY',
  rows: [
    {
      assetKey: 'BAR:24',
      kind: 'GoldBar',
      purity: '24K',
      currency: null,
      coinCode: null,
      buy: 6700,
      sell: 6730,
    },
  ],
  pricesAsOf: '2026-09-28T09:00:00Z',
  serverTime: '2026-09-28T09:00:00Z',
};

/** Colour alone does not say which way a price moved — an arrow does, for everyone. */
describe('TvBoard', () => {
  it('marks a price that went up with ▲ and one that went down with ▼', async () => {
    await TestBed.configureTestingModule({
      imports: [TvBoard],
      providers: [provideTranslocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(TvBoard);
    fixture.componentRef.setInput('board', board);
    fixture.componentRef.setInput('stale', false);
    fixture.componentRef.setInput('clock', new Date('2026-09-28T09:00:00Z'));
    fixture.componentRef.setInput('moves', new Map([['BAR:24', { buy: 1, sell: -1 }]]));
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelector('.tv-buy .tv-move')?.textContent).toBe('▲');
    expect(el.querySelector('.tv-sell .tv-move')?.textContent).toBe('▼');
  });
});
