import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type {
  BarRateDto,
  CoinRateDto,
  SaveValuationSettingsCommand,
  ScrapRateDto,
  ShopFineRateDto,
} from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi, type Mock } from 'vitest';
import { ValuationSettings } from './valuation-settings';

/** The two rows these cases need — 22K is the one a shop argues about, 14K the one it forgets. */
const SAVED: ScrapRateDto[] = [
  { purity: '14K', buyFineness: 0.585, sellFineness: 0.585, pureFineness: 0.585 },
  { purity: '22K', buyFineness: 0.89, sellFineness: 0.93, pureFineness: 0.916 },
];

/** The çeyrek the whole spec §1.3 is written around: bought at 1,585, sold at 1,625, counted at 1,605. */
const COINS: CoinRateDto[] = [
  {
    goldCoinId: 1,
    code: 'CEYREK_YENI',
    buyPureGoldGrams: 1.585,
    sellPureGoldGrams: 1.625,
    pureGoldGrams: 1.605,
  },
];

/** A round has altın gram rate, so the price preview stays checkable by eye. */
const HAS_GRAM_RATE = 7000;

/** One bar hallmark at its stamp, which is what an unconfigured shop is handed. */
const BARS: BarRateDto[] = [{ purity: '24K', pureFineness: 0.995 }];

/**
 * One pair the shop has set and one it has not, so both halves of "who is answering" are on screen.
 *
 * <p>The set one sits 25% under the market on purpose: that is what the drift warning is for, and a
 * fixture that stayed inside the band would never draw it.</p>
 */
const FINE_RATES: ShopFineRateDto[] = [
  {
    metal: 'Gold',
    currency: 'TRY',
    gramPrice: 5250,
    setAt: '2026-09-20T09:15:00Z',
    feedGramPrice: 7000,
    feedAsOf: '2026-09-20T14:32:00Z',
  },
  {
    metal: 'Silver',
    currency: 'TRY',
    gramPrice: null,
    setAt: null,
    feedGramPrice: 60,
    feedAsOf: '2026-09-20T14:32:00Z',
  },
];

type Sheet = FieldTree<{
  scrapRates: {
    purity: string;
    buyFineness: number | null;
    sellFineness: number | null;
    pureFineness: number | null;
  }[];
  coinRates: {
    goldCoinId: number;
    code: string;
    buyPureGoldGrams: number | null;
    sellPureGoldGrams: number | null;
    pureGoldGrams: number | null;
  }[];
  barRates: { purity: string; pureFineness: number | null }[];
  fineRates: { metal: string; currency: string; gramPrice: number | null }[];
}>;

type SaveCall = (command: SaveValuationSettingsCommand) => Observable<void>;

interface Rendered {
  fixture: ComponentFixture<ValuationSettings>;
  sheet: Sheet;
  save: Mock<SaveCall>;
  host: HTMLElement;
  text: () => string;
  submit: () => Promise<void>;
}

async function render(saveResult: () => Observable<void> = () => of(undefined)): Promise<Rendered> {
  const save = vi.fn<SaveCall>(() => saveResult());

  await TestBed.configureTestingModule({
    imports: [ValuationSettings],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: ValuationSettingsService,
        useValue: {
          getValuationSettings: () =>
            of({
              scrapRates: SAVED.map((rate) => ({ ...rate })),
              coinRates: COINS.map((rate) => ({ ...rate })),
              barRates: BARS.map((rate) => ({ ...rate })),
              fineRates: FINE_RATES.map((rate) => ({ ...rate })),
            }),
          saveValuationSettings: save,
        } as unknown as ValuationSettingsService,
      },
      {
        provide: ExchangeRatesService,
        useValue: {
          getMetalGramRate: () => of({ gramRate: HAS_GRAM_RATE, provider: 'Harem' }),
        } as unknown as ExchangeRatesService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(ValuationSettings);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;

  return {
    fixture,
    // The form is the component's own; reaching it is how a spec types without driving
    // p-inputnumber's keystroke handling, which is PrimeNG's to test.
    sheet: (fixture.componentInstance as unknown as { sheetForm: Sheet }).sheetForm,
    save,
    host,
    text: () => (host.textContent ?? '').replace(/\s+/g, ' '),
    // Settled twice: the submission action resolves after the click's own change detection, and
    // the errors it hands back only reach the template on the pass after that.
    submit: async () => {
      host.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
      await settle();
      await settle();
    },
  };
}

describe('ValuationSettings', () => {
  it('saves the whole board — scrap, sarrafiye, bullion and the shop has price — as it stands', async () => {
    const { sheet, save, submit } = await render();

    sheet.scrapRates[1].pureFineness().value.set(0.9);
    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0]).toEqual({
      scrapRates: [
        { purity: '14K', buyFineness: 0.585, sellFineness: 0.585, pureFineness: 0.585 },
        { purity: '22K', buyFineness: 0.89, sellFineness: 0.93, pureFineness: 0.9 },
      ],
      coinRates: [
        {
          goldCoinId: 1,
          code: 'CEYREK_YENI',
          buyPureGoldGrams: 1.585,
          sellPureGoldGrams: 1.625,
          pureGoldGrams: 1.605,
        },
      ],
      barRates: [{ purity: '24K', pureFineness: 0.995 }],
      fineRates: [
        { metal: 'Gold', currency: 'TRY', gramPrice: 5250 },
        { metal: 'Silver', currency: 'TRY', gramPrice: null },
      ],
    });
  });

  it('refuses a coin bought above its selling figure — the one ordering rule scrap does not have', async () => {
    const { sheet, save, submit } = await render();

    sheet.coinRates[0].buyPureGoldGrams().value.set(1.7);
    await submit();

    expect(save).not.toHaveBeenCalled();
    expect(sheet.coinRates[0].buyPureGoldGrams().errors().map((e) => e.kind)).toContain(
      'coinBuyOverSell',
    );
  });

  it('prices a coin at the has rate the counter uses, from the figure being typed rather than the one saved', async () => {
    const { sheet, fixture, text } = await render();

    // The shop's own has fiyatı outranks the feed, as it does in Valuer: 1,585 × 5.250 and 1,625 × 5.250.
    expect(text()).toMatch(/8[.,]321[.,]25/);
    expect(text()).toMatch(/8[.,]531[.,]25/);

    // Cleared, the pair hands back to the feed: 1,585 × 7.000 and 1,625 × 7.000.
    sheet.fineRates[0].gramPrice().value.set(null);
    fixture.detectChanges();

    expect(text()).toMatch(/11[.,]095/);
    expect(text()).toMatch(/11[.,]375/);

    sheet.coinRates[0].sellPureGoldGrams().value.set(1.63);
    fixture.detectChanges();

    expect(text()).toMatch(/11[.,]410/);
  });

  it('holds a cleared box back rather than sending it as zero', async () => {
    const { sheet, save, submit } = await render();

    sheet.scrapRates[0].buyFineness().value.set(null);
    await submit();

    expect(save).not.toHaveBeenCalled();
    expect(sheet.scrapRates[0].buyFineness().invalid()).toBe(true);
  });

  it('puts a refusal the server names under the box it names', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: { errors: { 'scrapRates[1].pureFineness': ['Has milyemi 1’den büyük olamaz.'] } },
    });
    const { sheet, submit, text } = await render(() => throwError(() => refusal));

    await submit();

    expect(sheet.scrapRates[1].pureFineness().errors()).toEqual([
      expect.objectContaining({ kind: 'server', message: 'Has milyemi 1’den büyük olamaz.' }),
    ]);
    expect(sheet.scrapRates[0].pureFineness().errors()).toEqual([]);
    expect(text()).toContain('Has milyemi 1’den büyük olamaz.');
  });

  // Buying or selling over the mark is a price the fiş already shows the cost of; counting over it
  // is gold the drawer and the profit claim without it being there.
  it('warns only when a scrap çarpan counts more gold than the mark holds', async () => {
    const { sheet, fixture, text } = await render();

    expect(text()).not.toContain('valuationSettings.countsOverHallmark');

    sheet.scrapRates[1].pureFineness().value.set(0.93);
    fixture.detectChanges();

    expect(text()).toContain('valuationSettings.countsOverHallmark');
  });

  /**
   * A bar over its hallmark is the ordinary case — the premium the market pays for a certified
   * piece — so the scrap warning must stay quiet for it, and the box must accept the figure.
   */
  it('takes a bullion çarpan above 1 without warning about it', async () => {
    const { sheet, fixture, save, submit, text } = await render();

    sheet.barRates[0].pureFineness().value.set(1.002);
    fixture.detectChanges();

    expect(text()).not.toContain('valuationSettings.countsOverHallmark');
    expect(sheet.barRates[0].pureFineness().invalid()).toBe(false);

    await submit();
    expect(save.mock.calls[0][0].barRates).toEqual([{ purity: '24K', pureFineness: 1.002 }]);
  });

  /** Past the digit-slip ceiling the sheet refuses to go out at all. */
  it('refuses a bullion çarpan past the ceiling', async () => {
    const { sheet, save, submit } = await render();

    sheet.barRates[0].pureFineness().value.set(10.02);
    await submit();

    expect(save).not.toHaveBeenCalled();
    expect(sheet.barRates[0].pureFineness().invalid()).toBe(true);
  });

  /**
   * <b>An empty has fiyatı is a complete answer</b>, unlike every other box on the sheet: it is how
   * "follow the feed" is written, all the way through to the column.
   */
  it('sends a cleared has price as null rather than holding the sheet back', async () => {
    const { host, save, submit } = await render();

    // By its accessible name rather than its text: the control is icon-only, which is the rule for a
    // label that will not fit a phone row — and the name is the whole of what a screen reader gets.
    const clear = host.querySelectorAll<HTMLButtonElement>(
      'button[aria-label="valuationSettings.clearRate"]',
    );

    // One per pair, and only the one with a figure of its own is live.
    expect(clear).toHaveLength(2);
    expect(clear[0].disabled).toBe(false);
    expect(clear[1].disabled).toBe(true);

    clear[0].click();

    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0].fineRates).toEqual([
      { metal: 'Gold', currency: 'TRY', gramPrice: null },
      { metal: 'Silver', currency: 'TRY', gramPrice: null },
    ]);
  });

  /**
   * The one guard on a figure that outranks the market: a shop price 25% off it says so on screen.
   * Clearing the figure takes the warning with it — there is nothing left to have drifted.
   */
  it('says how far a shop has price has drifted from the market, and stops once it is cleared', async () => {
    const { sheet, fixture, text } = await render();

    expect(text()).toContain('valuationSettings.rateDrifted');

    sheet.fineRates[0].gramPrice().value.set(7000);
    fixture.detectChanges();
    expect(text()).not.toContain('valuationSettings.rateDrifted');

    sheet.fineRates[0].gramPrice().value.set(null);
    fixture.detectChanges();
    expect(text()).not.toContain('valuationSettings.rateDrifted');
  });

  /**
   * The page-level answer to "which figure do these çarpanlar multiply": the shop's own has fiyatı
   * while it has one, the feed's has altın alış once it is cleared — live off the edit buffer.
   */
  it('names the has price the çarpanlar are multiplied by', async () => {
    const { sheet, fixture, text } = await render();

    expect(text()).toContain('valuationSettings.rateInForce.shop');
    expect(text()).not.toContain('valuationSettings.rateInForce.feed');

    sheet.fineRates[0].gramPrice().value.set(null);
    fixture.detectChanges();

    expect(text()).toContain('valuationSettings.rateInForce.feed');
    expect(text()).not.toContain('valuationSettings.rateInForce.shop');
  });

  /** Which of the three sources is answering, per pair, with the date a shop figure carries. */
  it('says whether a pair follows the feed or the shop', async () => {
    const { text } = await render();

    expect(text()).toContain('valuationSettings.shopSetAt');
    expect(text()).toContain('valuationSettings.followsFeed');
  });
});
