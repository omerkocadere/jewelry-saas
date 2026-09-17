import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import type { SaveValuationSettingsCommand, ScrapRateDto } from '@core/api/models';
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

type Sheet = FieldTree<{
  scrapRates: {
    purity: string;
    buyFineness: number | null;
    sellFineness: number | null;
    pureFineness: number | null;
  }[];
}>;

type SaveCall = (command: SaveValuationSettingsCommand) => Observable<void>;

interface Rendered {
  fixture: ComponentFixture<ValuationSettings>;
  sheet: Sheet;
  save: Mock<SaveCall>;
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
          getValuationSettings: () => of({ scrapRates: SAVED.map((rate) => ({ ...rate })) }),
          saveValuationSettings: save,
        } as unknown as ValuationSettingsService,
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
  it('saves the whole sheet, three milyem per hallmark, as it stands', async () => {
    const { sheet, save, submit } = await render();

    sheet.scrapRates[1].pureFineness().value.set(0.9);
    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][0]).toEqual({
      scrapRates: [
        { purity: '14K', buyFineness: 0.585, sellFineness: 0.585, pureFineness: 0.585 },
        { purity: '22K', buyFineness: 0.89, sellFineness: 0.93, pureFineness: 0.9 },
      ],
    });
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
  it('warns only when a has milyemi counts more gold than the mark holds', async () => {
    const { sheet, fixture, text } = await render();

    expect(text()).not.toContain('valuationSettings.countsOverHallmark');

    sheet.scrapRates[1].pureFineness().value.set(0.93);
    fixture.detectChanges();

    expect(text()).toContain('valuationSettings.countsOverHallmark');
  });
});
