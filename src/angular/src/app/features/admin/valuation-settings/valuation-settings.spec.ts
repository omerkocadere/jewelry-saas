import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { ExchangeRatesService } from '@core/api/exchange-rates/exchange-rates.service';
import type {
  CashRateDto,
  CoinRateDto,
  SaveValuationSettingsCommand,
  FinenessRateDto,
  TenantFineRateDto,
} from '@core/api/models';
import { ValuationSettingsService } from '@core/api/valuation-settings/valuation-settings.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi, type Mock } from 'vitest';
import { ValuationSettings } from './valuation-settings';

/**
 * The rows these cases need — 22K is the one a tenant argues about, 14K the one it forgets, and 24K is gram
 * altın: the one row a counter hands out, so the one whose satış is a real price.
 */
const SAVED: FinenessRateDto[] = [
  { purity: '14K', buyFineness: 0.585, sellFineness: 0.585, pureFineness: 0.585 },
  { purity: '22K', buyFineness: 0.89, sellFineness: 0.93, pureFineness: 0.916 },
  { purity: '24K', buyFineness: 0.985, sellFineness: 0.995, pureFineness: 0.995 },
];

/** The çeyrek the whole spec §1.3 is written around: bought at 1,585, sold at 1,625, counted at 1,605. */
const COINS: CoinRateDto[] = [
  {
    goldCoinId: 1,
    code: 'CEYREK_YENI',
    buyPureGoldGrams: 1.585,
    sellPureGoldGrams: 1.625,
    pureGoldGrams: 1.605,
    catalogPureGoldGrams: 1.605,
  },
];

/** A round has altın gram rate, so the price preview stays checkable by eye. */
const HAS_GRAM_RATE = 7000;

/** The silver bar's one hallmark at its stamp, which is what an unconfigured tenant is handed. */
const SILVER_BARS: FinenessRateDto[] = [
  { purity: '999', buyFineness: 0.999, sellFineness: 0.999, pureFineness: 0.999 },
];

/**
 * One pair the tenant has set and one it has not, so both halves of "who is answering" are on screen.
 *
 * <p>The set one sits 25% under the market on purpose: that is what the drift warning is for, and a
 * fixture that stayed inside the band would never draw it.</p>
 */
const FINE_RATES: TenantFineRateDto[] = [
  {
    metal: 'Gold',
    currency: 'TRY',
    gramPrice: 5250,
    setAt: '2026-09-20T09:15:00Z',
    feedGramPrice: 7000,
    feedAsOf: '2026-09-20T14:32:00Z',
    feedProvider: 'Harem',
    feedSymbol: 'ALTIN',
  },
  {
    metal: 'Silver',
    currency: 'TRY',
    gramPrice: null,
    setAt: null,
    feedGramPrice: 60,
    feedAsOf: '2026-09-20T14:32:00Z',
    feedProvider: 'Harem',
    feedSymbol: 'GUMUSD/EURUSD',
  },
];

const CURRENCIES = [
  { currency: 'USD', buyMargin: 0, sellMargin: 0 },
  { currency: 'EUR', buyMargin: 0, sellMargin: 0 },
] as const;

type Sheet = FieldTree<{
  goldRates: {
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
  silverBarRates: {
    purity: string;
    buyFineness: number | null;
    sellFineness: number | null;
    pureFineness: number | null;
  }[];
  fineRates: { metal: string; currency: string; gramPrice: number | null }[];
  currencyRates: { currency: string; buyMargin: number | null; sellMargin: number | null }[];
  pureGoldRate: { buyFineness: number | null; sellFineness: number | null };
}>;

type SaveCall = (command: SaveValuationSettingsCommand) => Observable<void>;

/** The six cards, in the order they sit on the page — each its own form with its own Kaydet. */
type Section = 'gold' | 'coin' | 'pureGold' | 'silverBar' | 'fine' | 'currency';
const SECTIONS: readonly Section[] = ['gold', 'coin', 'pureGold', 'silverBar', 'fine', 'currency'];

interface SectionForms {
  goldForm: Pick<Sheet, 'goldRates'>;
  coinForm: Pick<Sheet, 'coinRates'>;
  pureGoldForm: Pick<Sheet, 'pureGoldRate'>;
  silverBarForm: Pick<Sheet, 'silverBarRates'>;
  fineForm: Pick<Sheet, 'fineRates'>;
  currencyForm: Pick<Sheet, 'currencyRates'>;
}

interface Rendered {
  fixture: ComponentFixture<ValuationSettings>;
  sheet: Sheet;
  save: Mock<SaveCall>;
  host: HTMLElement;
  text: () => string;
  /** Presses one card's own Kaydet. */
  submit: (section: Section) => Promise<void>;
  /** Presses a row's "back to the default" on one card — the `index`th row of that card. */
  reset: (section: Section, index: number) => Promise<void>;
  /** A card's row resets, in row order. */
  resets: (section: Section) => HTMLButtonElement[];
}

function sheetOf(forms: SectionForms): Sheet {
  return {
    goldRates: forms.goldForm.goldRates,
    coinRates: forms.coinForm.coinRates,
    silverBarRates: forms.silverBarForm.silverBarRates,
    fineRates: forms.fineForm.fineRates,
    currencyRates: forms.currencyForm.currencyRates,
    pureGoldRate: forms.pureGoldForm.pureGoldRate,
  } as unknown as Sheet;
}

/** The default fake's kur, per note — overridable per case so a spec can fail one note without the other. */
type CashRateFake = (params: { Currency: string }) => Observable<CashRateDto>;
const defaultCashRate: CashRateFake = ({ Currency }) =>
  of({
    currency: Currency,
    bid: 48.961,
    ask: 49.041,
    asOf: '2026-09-29T09:00:00Z',
  }) as Observable<CashRateDto>;

async function render(
  saveResult: () => Observable<void> = () => of(undefined),
  options: {
    getCashRate?: CashRateFake;
    currencyRates?: readonly (typeof CURRENCIES)[number][];
  } = {},
): Promise<Rendered> {
  const save = vi.fn<SaveCall>(() => saveResult());
  const getCashRate = options.getCashRate ?? defaultCashRate;

  await TestBed.configureTestingModule({
    imports: [ValuationSettings],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The two sentences read back here: which bound a refused figure is told.
      provideTranslocoTesting({
        'validation.min': '{{field}} >= {{min}}',
        'validation.max': '{{field}} <= {{max}}',
      }),
      {
        provide: ValuationSettingsService,
        useValue: {
          getValuationSettings: () =>
            of({
              goldRates: SAVED.map((rate) => ({ ...rate })),
              coinRates: COINS.map((rate) => ({ ...rate })),
              silverBarRates: SILVER_BARS.map((rate) => ({ ...rate })),
              fineRates: FINE_RATES.map((rate) => ({ ...rate })),
              currencyRates: (options.currencyRates ?? CURRENCIES).map((rate) => ({ ...rate })),
              pureGoldRate: { buyFineness: 1, sellFineness: 1 },
            }),
          saveValuationSettings: save,
        } as unknown as ValuationSettingsService,
      },
      {
        provide: ExchangeRatesService,
        useValue: {
          getMetalGramRate: () => of({ gramRate: HAS_GRAM_RATE, provider: 'Harem' }),
          getCashRate,
        } as unknown as ExchangeRatesService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the sheet is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(ValuationSettings);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;
  const resets = (section: Section) => [
    ...host
      .querySelectorAll('form')
      .item(SECTIONS.indexOf(section))
      .querySelectorAll<HTMLButtonElement>('button[aria-label^="valuationSettings.resetRowOf"]'),
  ];

  return {
    fixture,
    // The forms are the component's own; reaching them is how a spec types without driving
    // p-inputnumber's keystroke handling, which is PrimeNG's to test. One object over the four so a
    // case reads `sheet.coinRates[0]` whichever card it lives on.
    sheet: sheetOf(fixture.componentInstance as unknown as SectionForms),
    save,
    host,
    text: () => (host.textContent ?? '').replace(/\s+/g, ' '),
    // Settled twice: the submission action resolves after the click's own change detection, and
    // the errors it hands back only reach the template on the pass after that.
    submit: async (section) => {
      const card = host.querySelectorAll('form').item(SECTIONS.indexOf(section));
      card.querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
      await settle();
      await settle();
    },
    // Settled first: a figure a case has just set enables the button only once the view has caught up.
    reset: async (section, index) => {
      await settle();
      resets(section)[index].click();
      await settle();
    },
    resets,
  };
}

describe('ValuationSettings', () => {
  /**
   * Each card saves its own rows; the command leaves a section it was not sent alone. The sheet is typed in
   * whole milyem — 900 — and goes out as the fraction the API takes, 0,9.
   */
  it('saves only the card whose Kaydet was pressed', async () => {
    const { sheet, save, submit } = await render();

    sheet.goldRates[1].pureFineness().value.set(900);
    await submit('gold');

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0]).toEqual({
      goldRates: [
        { purity: '14K', buyFineness: 0.585, sellFineness: 0.585, pureFineness: 0.585 },
        { purity: '22K', buyFineness: 0.89, sellFineness: 0.93, pureFineness: 0.9 },
        { purity: '24K', buyFineness: 0.985, sellFineness: 0.995, pureFineness: 0.995 },
      ],
      coinRates: [],
      silverBarRates: [],
      fineRates: [],
      currencyRates: [],
    });
  });

  /**
   * The has line of the price boards: its own card, its own Kaydet. The other cards leave it out, which
   * the command reads as "leave it as it is".
   */
  it('saves the has line on its own card, and nothing else', async () => {
    const { sheet, save, submit } = await render();

    sheet.pureGoldRate.buyFineness().value.set(995);
    sheet.pureGoldRate.sellFineness().value.set(1005);
    await submit('pureGold');

    expect(save.mock.calls[0][0]).toEqual({
      goldRates: [],
      coinRates: [],
      silverBarRates: [],
      fineRates: [],
      currencyRates: [],
      pureGoldRate: { buyFineness: 0.995, sellFineness: 1.005 },
    });
  });

  /**
   * Only a lira fiş trades a note at the tenant's spread, so the server sends a dollar or euro tenant no
   * spread rows — and the sheet offers no card whose figures the counter would never charge.
   */
  it('shows no spread card to a tenant whose books are not in lira', async () => {
    const { host, text } = await render(undefined, { currencyRates: [] });

    expect(host.querySelectorAll('form')).toHaveLength(SECTIONS.length - 1);
    expect(text()).not.toContain('valuationSettings.currencies');
  });

  it('never sends the has line with another card', async () => {
    const { save, submit } = await render();

    await submit('gold');

    expect(save.mock.calls[0][0]).not.toHaveProperty('pureGoldRate');
  });

  /** Buying a gram of has for more than a gram of has loses metal on every purchase. */
  it('holds back has bought above has, and has sold below it', async () => {
    const { sheet, save, submit } = await render();

    sheet.pureGoldRate.buyFineness().value.set(1001);
    await submit('pureGold');
    sheet.pureGoldRate.buyFineness().value.set(995);
    sheet.pureGoldRate.sellFineness().value.set(999);
    await submit('pureGold');

    expect(save).not.toHaveBeenCalled();
  });

  it('previews the has line the board will show, at the figures being typed', async () => {
    const { sheet, fixture, text } = await render();

    sheet.pureGoldRate.buyFineness().value.set(995);
    sheet.pureGoldRate.sellFineness().value.set(1005);
    fixture.detectChanges();

    // 995 milyem is 0,995 of a gram: × 7.000, and 1005 likewise.
    expect(text()).toMatch(/6[.,]965/);
    expect(text()).toMatch(/7[.,]035/);
  });

  /** "Back to the default" is the figure the counter uses with nothing set — here the catalog's 1,605. */
  it('puts a coin back at the catalog’s has on all three figures, for Kaydet to save', async () => {
    const { sheet, save, reset, submit } = await render();

    await reset('coin', 0);

    expect(
      [
        sheet.coinRates[0].buyPureGoldGrams,
        sheet.coinRates[0].sellPureGoldGrams,
        sheet.coinRates[0].pureGoldGrams,
      ].map((field) => field().value()),
    ).toEqual([1.605, 1.605, 1.605]);
    expect(save).not.toHaveBeenCalled();

    await submit('coin');
    expect(save.mock.calls[0][0].coinRates).toEqual([
      { goldCoinId: 1, buyPureGoldGrams: 1.605, sellPureGoldGrams: 1.605, pureGoldGrams: 1.605 },
    ]);
  });

  it('puts a hallmark row back at its hallmark, and has nothing to reset on a row already there', async () => {
    const { sheet, reset, resets } = await render();

    // 14K sits at its stamp in the fixture; 22K and gram altın do not.
    expect(resets('gold').map((button) => button.disabled)).toEqual([true, false, false]);

    await reset('gold', 1);

    expect(
      [
        sheet.goldRates[1].buyFineness,
        sheet.goldRates[1].sellFineness,
        sheet.goldRates[1].pureFineness,
      ].map((field) => field().value()),
    ).toEqual([916, 916, 916]);
    expect(resets('gold')[1].disabled).toBe(true);
  });

  it('puts the has line back at the has itself, and a note back at no spread', async () => {
    const { sheet, reset } = await render();

    sheet.pureGoldRate.buyFineness().value.set(995);
    sheet.currencyRates[0].sellMargin().value.set(0.25);
    await reset('pureGold', 0);
    await reset('currency', 0);

    expect([
      sheet.pureGoldRate.buyFineness().value(),
      sheet.pureGoldRate.sellFineness().value(),
    ]).toEqual([1000, 1000]);
    expect([
      sheet.currencyRates[0].buyMargin().value(),
      sheet.currencyRates[0].sellMargin().value(),
    ]).toEqual([0, 0]);
  });

  /** A dollar's spread is the tenant's own trade against lira: its own card, its own Kaydet. */
  it('saves the dollar and euro spread on its own card, and nothing else', async () => {
    const { sheet, save, submit } = await render();

    sheet.currencyRates[0].buyMargin().value.set(0.2);
    sheet.currencyRates[0].sellMargin().value.set(0.15);
    await submit('currency');

    expect(save.mock.calls[0][0]).toEqual({
      goldRates: [],
      coinRates: [],
      silverBarRates: [],
      fineRates: [],
      currencyRates: [
        { currency: 'USD', buyMargin: 0.2, sellMargin: 0.15 },
        { currency: 'EUR', buyMargin: 0, sellMargin: 0 },
      ],
    });
  });

  /** Under the bid on the way in would pay more than the market: a loss on every note taken in. */
  it('holds back a negative spread', async () => {
    const { sheet, save, submit } = await render();

    sheet.currencyRates[0].buyMargin().value.set(-0.1);
    await submit('currency');

    expect(save).not.toHaveBeenCalled();
  });

  /**
   * A save reloads the whole answer. The card that was not saved sees its own slice unchanged and
   * keeps what is being typed into it, rather than being wiped back to the server's figures.
   */
  it('keeps another card’s unsaved edit when one card saves', async () => {
    const { sheet, submit } = await render();

    sheet.coinRates[0].sellPureGoldGrams().value.set(1.63);
    sheet.goldRates[1].pureFineness().value.set(900);
    await submit('gold');

    expect(sheet.coinRates[0].sellPureGoldGrams().value()).toBe(1.63);
  });

  /** A card with a refused figure holds only itself back: the others still save. */
  it('saves one card while another holds a refusal', async () => {
    const { sheet, save, submit } = await render();

    sheet.coinRates[0].buyPureGoldGrams().value.set(1.61);
    await submit('silverBar');

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0].silverBarRates).toHaveLength(1);
  });

  /** alış ≤ çarpan ≤ satış: a çeyrek bought over what it counts books a loss on every purchase. */
  it('refuses a coin bought above its çarpan, under the box that crossed the line', async () => {
    const { sheet, save, submit } = await render();

    sheet.coinRates[0].buyPureGoldGrams().value.set(1.61);
    await submit('coin');

    expect(save).not.toHaveBeenCalled();
    expect(
      sheet.coinRates[0]
        .buyPureGoldGrams()
        .errors()
        .map((e) => e.kind),
    ).toContain('buyOverPure');
  });

  it('prices a coin at the live feed rate, from the figure being typed rather than the one saved', async () => {
    const { sheet, fixture, text } = await render();

    // 1,585 × 7.000 and 1,625 × 7.000 — the fixture's own has fiyatı of 5.250 counts has, it never
    // prices: the counter quotes off the live feed alone.
    expect(text()).toMatch(/11[.,]095/);
    expect(text()).not.toMatch(/8[.,]321/);
    expect(text()).toMatch(/11[.,]375/);

    sheet.coinRates[0].sellPureGoldGrams().value.set(1.63);
    fixture.detectChanges();

    expect(text()).toMatch(/11[.,]410/);
  });

  it('holds a cleared box back rather than sending it as zero', async () => {
    const { sheet, save, submit } = await render();

    sheet.goldRates[0].buyFineness().value.set(null);
    await submit('gold');

    expect(save).not.toHaveBeenCalled();
    expect(sheet.goldRates[0].buyFineness().invalid()).toBe(true);
  });

  it('puts a refusal the server names under the box it names', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: { errors: { 'goldRates[1].pureFineness': ['Has milyemi 1’den büyük olamaz.'] } },
    });
    const { sheet, submit, text } = await render(() => throwError(() => refusal));

    await submit('gold');

    expect(sheet.goldRates[1].pureFineness().errors()).toEqual([
      expect.objectContaining({ kind: 'server', message: 'Has milyemi 1’den büyük olamaz.' }),
    ]);
    expect(sheet.goldRates[0].pureFineness().errors()).toEqual([]);
    expect(text()).toContain('Has milyemi 1’den büyük olamaz.');
  });

  /**
   * Row problems are the row's own: gold counted over its mark is refused under that row's çarpan box,
   * and nothing is raised at the top of the page.
   */
  it('refuses gold counted over its mark, under that row’s box', async () => {
    const { sheet, fixture, save, submit } = await render();

    sheet.goldRates[1].sellFineness().value.set(940);
    sheet.goldRates[1].pureFineness().value.set(930);
    fixture.detectChanges();
    await submit('gold');

    expect(save).not.toHaveBeenCalled();
    expect(sheet.goldRates[1].pureFineness().errors()).toEqual([
      expect.objectContaining({ kind: 'pureOverHallmark', mark: 916 }),
    ]);
    expect(sheet.goldRates[0].pureFineness().errors()).toEqual([]);
  });

  /** Sold under what it counts: every sale on that row would lose metal. */
  it('refuses gold sold under its çarpan', async () => {
    const { sheet, save, submit } = await render();

    sheet.goldRates[1].sellFineness().value.set(910);
    await submit('gold');

    expect(save).not.toHaveBeenCalled();
    expect(
      sheet.goldRates[1]
        .sellFineness()
        .errors()
        .map((e) => e.kind),
    ).toContain('sellUnderPure');
  });

  /**
   * Gram altın is the 24K row, and a certified piece sells above its metal — so its satış may pass
   * 1000. Its alış and çarpan may not: what a tenant pays and counts never passes the metal itself.
   */
  it('takes gram altın sold above 1000, and refuses it bought or counted above', async () => {
    const { sheet, fixture, save, submit } = await render();

    sheet.goldRates[2].sellFineness().value.set(1005);
    fixture.detectChanges();
    await submit('gold');

    expect(save.mock.calls[0][0].goldRates?.[2]).toEqual({
      purity: '24K',
      buyFineness: 0.985,
      sellFineness: 1.005,
      pureFineness: 0.995,
    });

    sheet.goldRates[2].buyFineness().value.set(1001);
    await submit('gold');

    expect(sheet.goldRates[2].buyFineness().invalid()).toBe(true);
    expect(save).toHaveBeenCalledTimes(1);
  });

  /** gram altın is counted at 995 at most, like every karat — its mark is a ceiling for the çarpan. */
  it('refuses gram altın counted over its 995 mark', async () => {
    const { sheet, fixture, save, submit } = await render();

    // 996 and satış beside it: past the 995 mark and under the 1000 box ceiling, so the mark alone speaks.
    sheet.goldRates[2].sellFineness().value.set(1000);
    sheet.goldRates[2].pureFineness().value.set(996);
    fixture.detectChanges();
    await submit('gold');

    expect(save).not.toHaveBeenCalled();
    expect(sheet.goldRates[2].pureFineness().errors()).toEqual([
      expect.objectContaining({ kind: 'pureOverHallmark', mark: 995 }),
    ]);
  });

  /**
   * A silver bar over its hallmark is the ordinary case — the premium the market pays for a certified
   * piece — so the gold warning must stay quiet for it, and the box must accept the figure.
   */
  it('takes a silver bar çarpan above 1000 — the one card where the mark is not a ceiling', async () => {
    const { sheet, fixture, save, submit } = await render();

    sheet.silverBarRates[0].sellFineness().value.set(1010);
    sheet.silverBarRates[0].pureFineness().value.set(1005);
    fixture.detectChanges();

    expect(sheet.silverBarRates[0].pureFineness().invalid()).toBe(false);

    await submit('silverBar');
    expect(save.mock.calls[0][0].silverBarRates).toEqual([
      { purity: '999', buyFineness: 0.999, sellFineness: 1.01, pureFineness: 1.005 },
    ]);
  });

  /** A silver bar's own alış and satış milyemi, held to the same no-loss rule as every other row. */
  it('takes a silver bar’s buying and selling milyem, and refuses buying above its çarpan', async () => {
    const { sheet, save, submit } = await render();

    sheet.silverBarRates[0].buyFineness().value.set(1010);
    sheet.silverBarRates[0].sellFineness().value.set(1005);
    await submit('silverBar');

    expect(save).not.toHaveBeenCalled();
    expect(
      sheet.silverBarRates[0]
        .buyFineness()
        .errors()
        .map((e) => e.kind),
    ).toContain('buyOverPure');

    sheet.silverBarRates[0].buyFineness().value.set(990);
    await submit('silverBar');

    expect(save.mock.calls[0][0].silverBarRates).toEqual([
      { purity: '999', buyFineness: 0.99, sellFineness: 1.005, pureFineness: 0.999 },
    ]);
  });

  /** Sarrafiye's two prices are çarpanlar — has grams per piece — not a milyem on a gram. */
  it('names a coin’s two prices as multipliers, and gold’s as milyem', async () => {
    const { text } = await render();

    expect(text()).toContain('valuationSettings.buyMultiplier');
    expect(text()).toContain('valuationSettings.sellMultiplier');
    expect(text()).toContain('valuationSettings.buyFineness');
  });

  /** Past the digit-slip ceiling the sheet refuses to go out at all. */
  it('refuses a silver bar çarpan past the ceiling', async () => {
    const { sheet, save, submit } = await render();

    sheet.silverBarRates[0].pureFineness().value.set(10020);
    await submit('silverBar');

    expect(save).not.toHaveBeenCalled();
    expect(sheet.silverBarRates[0].pureFineness().invalid()).toBe(true);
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

    await submit('fine');

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0].fineRates).toEqual([
      { metal: 'Gold', currency: 'TRY', gramPrice: null },
      { metal: 'Silver', currency: 'TRY', gramPrice: null },
    ]);
  });

  /**
   * The one guard on a figure that outranks the market: a tenant price 25% off it says so on screen.
   * Clearing the figure takes the warning with it — there is nothing left to have drifted.
   */
  it('says how far a tenant has price has drifted from the market, and stops once it is cleared', async () => {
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
   * "Has gümüş · Euro · €1,33" is only checkable if the row says where €1,33 came from — the feed, its
   * symbol, and for a pair the feed does not quote, how it was worked out — and whether it is still
   * moving at all.
   */
  it('says where each market figure came from, and when it has stopped moving', async () => {
    const { text } = await render();

    expect(text()).toContain('rateProvider.Harem / valuationSettings.feedSymbol.ALTIN');
    expect(text()).toContain('valuationSettings.feedSymbol.GUMUSD_EURUSD');
    // The fixture's figures are days old by the time this runs.
    expect(text()).toContain('valuationSettings.feedStale');
  });

  /** Which of the three sources is answering, per pair, with the date a tenant figure carries. */
  it('says whether a pair follows the feed or the tenant', async () => {
    const { text } = await render();

    expect(text()).toContain('valuationSettings.tenantSetAt');
    expect(text()).toContain('valuationSettings.followsFeed');
  });

  /** The jeweler sees the kur a spread charges before saving it — "5" instead of "0,50" shows at once. */
  it('previews the kur each spread charges, as it is typed', async () => {
    const { fixture, sheet, text } = await render();

    sheet.currencyRates[0].sellMargin().value.set(0.3);
    sheet.currencyRates[0].buyMargin().value.set(0.2);
    fixture.detectChanges();

    // Market ask 49.041 + 0.30 and bid 48.961 − 0.20 — to a kur's own four places, not money's two — in
    // whichever separator the test locale writes.
    expect(text()).toMatch(/49[.,]341\b/);
    expect(text()).toMatch(/48[.,]761\b/);
  });

  /**
   * One note's feed failing must not blank the other note's preview: each `getCashRate` call is its
   * own, so a dead EUR feed still leaves USD's already-fetched rate on screen.
   */
  it('keeps one note’s preview when the other note’s kur fails to load', async () => {
    const { fixture, sheet, text } = await render(undefined, {
      getCashRate: ({ Currency }) =>
        Currency === 'EUR'
          ? throwError(() => new HttpErrorResponse({ status: 500 }))
          : (of({
              currency: Currency,
              bid: 48.961,
              ask: 49.041,
              asOf: '2026-09-29T09:00:00Z',
            }) as Observable<CashRateDto>),
    });

    sheet.currencyRates[0].sellMargin().value.set(0.3);
    fixture.detectChanges();

    expect(text()).toMatch(/49[.,]341\b/);
    expect(text()).toContain('valuationSettings.noCashRate');
  });

  /**
   * A figure typed through the box PrimeNG draws, not written to the field — which is how every
   * other case here types. A bound handed to that box is a clamp: as focus leaves it, and on Enter,
   * a figure outside the bound becomes the bound and the form is told the bound. Here that was a
   * 22 ayar satış milyemi saved as 1,000 — gold sold at the price of has — by an owner who typed
   * 93 for 0,93 (the sheet was typed as fractions then); and an alış milyemi or a has fiyatı of the
   * bound itself by one who typed 0.
   */
  describe('a figure typed in the box itself', () => {
    /** A box as PrimeNG drew it, by the id its label points at. */
    const box = (host: HTMLElement, id: string) =>
      host.querySelector<HTMLInputElement>(`[id="${id}"]`)!;

    /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
    const ENDINGS = [
      ['the tap on "Kaydet"', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    /** A figure the sheet cannot hold: its card and box, the keys, how it stays, and what is said. */
    const REFUSED = [
      [
        'a satış milyemi typed as 9300 for 930',
        'gold',
        'sell-22K',
        '9300',
        '9300',
        'valuationSettings.sellFineness <= 2,000',
      ],
      [
        'an alış milyemi of nothing',
        'gold',
        'buy-22K',
        '0',
        '0',
        'valuationSettings.buyFineness >= 1',
      ],
      [
        'a has fiyatı of nothing',
        'fine',
        'rate-Gold-TRY',
        '0',
        '0.00',
        'valuationSettings.hasPrice >= 0.0001',
      ],
    ] as const;

    describe.each(REFUSED)('%s', (_, section, id, keys, shown, message) => {
      it.each(ENDINGS)('saves nothing and says which bound, on %s', async (__, ending) => {
        const { host, save, submit, text } = await render();
        const typed = numberBox(box(host, id));

        typed.type(keys);
        typed[ending]();
        await submit(section);

        expect(save).not.toHaveBeenCalled();
        // Still what the owner typed: the box has not turned it into the bound.
        expect(box(host, id).value).toBe(shown);
        expect(text()).toContain(message);
      });
    });

    /**
     * What a jeweler reads off the board is what the box shows: 890, not 0,890 — and never with a
     * thousands separator, which would write 1002 as "1.002" and read as the old 1,002.
     */
    it('shows a figure in whole milyem, with no thousands separator', async () => {
      const { host } = await render();

      expect(box(host, 'buy-22K').value).toBe('890');
      expect(box(host, 'sell-22K').value).toBe('930');
      expect(box(host, 'has-buy').value).toBe('1000');
    });

    it('saves the figure typed, as the fraction the API takes', async () => {
      const { host, save, submit } = await render();
      const typed = numberBox(box(host, 'sell-22K'));

      typed.type('950');
      typed.leave();
      await submit('gold');

      expect(save).toHaveBeenCalledOnce();
      expect(save.mock.calls[0][0].goldRates?.[1]).toMatchObject({
        purity: '22K',
        sellFineness: 0.95,
      });
    });

    /**
     * The old way of writing a milyem — "0,950" — is not a trap: a whole-number box takes no decimal sign, so
     * the keys land as 0950 and the box reads 950, the figure the jeweler meant. (A figure that drops a
     * digit — "0,89" for 0,890 — reads 89, and is as valid as any alış under its çarpan.)
     */
    it('reads a figure typed the old way, with its decimal sign, as the whole milyem it spelled', async () => {
      const { host, save, submit } = await render();
      const typed = numberBox(box(host, 'sell-22K'));

      typed.type('0.950');
      typed.leave();
      await submit('gold');

      expect(box(host, 'sell-22K').value).toBe('950');
      expect(save.mock.calls[0][0].goldRates?.[1]).toMatchObject({
        purity: '22K',
        sellFineness: 0.95,
      });
    });

    it('still keeps a minus sign out of a box', async () => {
      // Each box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it. A spread under the bid is a loss on every note taken in.
      const { host, sheet } = await render();

      numberBox(box(host, 'currency-buy-USD')).type('-5');

      expect(sheet.currencyRates[0].buyMargin().value()).toBe(5);
    });
  });
});
