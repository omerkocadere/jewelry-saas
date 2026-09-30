import { TestBed } from '@angular/core/testing';
import type { PriceScreenDto, PriceScreenRowDto } from '@core/api/models';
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

function line(assetKey: string, kind: PriceScreenRowDto['kind']): PriceScreenRowDto {
  return { assetKey, kind, purity: null, currency: null, coinCode: null, buy: 100, sell: 110 };
}

/** Colour alone does not say which way a price moved — an arrow does, for everyone. */
describe('TvBoard', () => {
  /**
   * Twelve coins beside has, gram and three karats, gram silver and two notes: the short sections share
   * the left column and the coins take the right, rather than gold and coins piled up on one side.
   */
  it('lays the short sections against the long one, and sizes the type by the taller column', async () => {
    await TestBed.configureTestingModule({
      imports: [TvBoard],
      providers: [provideTranslocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(TvBoard);
    fixture.componentRef.setInput('board', {
      ...board,
      rows: [
        line('PURE:GOLD', 'PureGold'),
        ...['BAR:24', 'SCRAP:22', 'SCRAP:18', 'SCRAP:14'].map((key) => line(key, 'GoldBar')),
        ...Array.from({ length: 12 }, (_, i) => line(`COIN:${i + 1}`, 'GoldCoin')),
        line('SBAR:999', 'SilverBar'),
        line('CASH:USD', 'Cash'),
        line('CASH:EUR', 'Cash'),
      ],
    });
    fixture.componentRef.setInput('stale', false);
    fixture.componentRef.setInput('clock', new Date('2026-09-28T09:00:00Z'));
    fixture.componentRef.setInput('moves', new Map());
    fixture.detectChanges();

    const el: HTMLElement = fixture.nativeElement;
    const columns = [...el.querySelectorAll('.tv-column')].map((column) =>
      [...column.querySelectorAll('.tv-group')].map((group) => group.getAttribute('aria-label')),
    );
    expect(columns).toEqual([
      ['priceScreen.group.gold', 'priceScreen.group.silver', 'priceScreen.group.currency'],
      ['priceScreen.group.coins'],
    ]);

    const style = el.querySelector<HTMLElement>('.tv-columns')!.style;
    expect(style.getPropertyValue('--cols')).toBe('2');
    expect(style.getPropertyValue('--ems')).toBe(String(13 * 1.5 + 0.5));
  });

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
    expect(el.querySelector('.tv-buy .move')?.textContent).toBe('▲');
    expect(el.querySelector('.tv-sell .move')?.textContent).toBe('▼');
  });

  /**
   * The column is sized for the longest figure and set right, so an arrow pinned to the column's edge
   * sits a whole figure away from a short one ("88,84"). It hangs off the figure itself instead.
   */
  it('hangs the arrow off the figure, not off the column', async () => {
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
    for (const side of ['.tv-buy', '.tv-sell']) {
      const arrow = el.querySelector(`${side} .move`);
      expect(arrow?.parentElement?.localName).toBe('app-board-figure');
      expect(arrow?.parentElement?.textContent).toMatch(/6[.,]?7[03]0/);
    }
  });

  /** The column headings carry the quote currency's symbol, in every language — never its ISO code. */
  it('heads the price columns with the lira symbol', async () => {
    await TestBed.configureTestingModule({
      imports: [TvBoard],
      providers: [provideTranslocoTesting()],
    }).compileComponents();
    const fixture = TestBed.createComponent(TvBoard);
    fixture.componentRef.setInput('board', board);
    fixture.componentRef.setInput('stale', false);
    fixture.componentRef.setInput('clock', new Date('2026-09-28T09:00:00Z'));
    fixture.componentRef.setInput('moves', new Map());
    fixture.detectChanges();

    const headings = [...(fixture.nativeElement as HTMLElement).querySelectorAll('.tv-col')];
    expect(headings.map((heading) => heading.textContent?.trim())).toEqual([
      'priceScreen.buy ₺',
      'priceScreen.sell ₺',
    ]);
  });
});
