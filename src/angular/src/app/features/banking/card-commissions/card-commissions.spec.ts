import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import type { BankCardCommissionsDto, SaveCardCommissionsCommand } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CardCommissions } from './card-commissions';

/** One terminal, selling tek çekim at 1,5 % and six instalments at 8 %. */
const SAVED: BankCardCommissionsDto[] = [
  {
    vaultId: 9,
    bankAccountName: 'Garanti',
    rows: [
      { instalments: 1, rate: 1.5 },
      { instalments: 6, rate: 8 },
    ],
  },
];

async function render() {
  const saveCardCommissions = vi.fn((command: SaveCardCommissionsCommand) => of(command));
  const toast = { success: vi.fn(), error: vi.fn() };

  await TestBed.configureTestingModule({
    imports: [CardCommissions],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The sentences read back here: which bound a refused rate is told, and that one is needed.
      provideTranslocoTesting({
        'validation.max': '{{field}} <= {{max}}',
        'validation.required': '{{field}} is required',
      }),
      {
        provide: CardCommissionsService,
        useValue: {
          // A copy per read: the sheet edits its own rows, never the answer it was handed.
          getCardCommissions: () =>
            of(SAVED.map((sheet) => ({ ...sheet, rows: sheet.rows.map((row) => ({ ...row })) }))),
          saveCardCommissions,
        } as unknown as CardCommissionsService,
      },
      { provide: ToastHelper, useValue: toast },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(CardCommissions);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  return { host: fixture.nativeElement as HTMLElement, saveCardCommissions, toast, settle };
}

/**
 * A rate typed through the box PrimeNG draws — an `ngModel` box on a plain row, on no form. Told the
 * ceiling as `[max]`, the box moved a typed 150 to 99,99 as focus left it, and on Enter, and "Kaydet"
 * stored that: the rate the counter then filled in on every card sale of the run. The box is told
 * `[min]="0"` only; the row refuses a rate over the ceiling and the sheet is not sent with one on it.
 */
describe('CardCommissions — a rate typed in its box', () => {
  /** Garanti's six-instalment rate box, as PrimeNG drew it. */
  const rateInput = (host: HTMLElement) => host.querySelector<HTMLInputElement>('[id="rate-9-6"]')!;

  /** The page header's "Kaydet". */
  const saveButton = (host: HTMLElement) =>
    [...host.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
      button.textContent?.includes('common.save'),
    )!;

  /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
  const ENDINGS = [
    ['the tap on "Kaydet"', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  it.each(ENDINGS)('saves nothing for a rate of 150, on %s', async (_, ending) => {
    const { host, saveCardCommissions, toast, settle } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('150');
    typed[ending]();
    await settle();

    // Still what was typed: the box has not turned it into the most it would take.
    expect(rateInput(host).value).toBe('150.00%');
    // Said under the row, named for its run.
    expect(host.textContent).toContain('cardCommission.instalments <= 99.99');

    saveButton(host).click();
    await settle();

    expect(saveCardCommissions).not.toHaveBeenCalled();
    // And said again with the terminal, for a row scrolled out of sight of the button.
    expect(toast.error).toHaveBeenCalledExactlyOnceWith(
      'Garanti · cardCommission.instalments <= 99.99',
    );
  });

  it('saves nothing for an emptied rate, and says the run needs one', async () => {
    // The box hands over no figure at all once emptied. Sent on as it came, the run went to the
    // server with no rate for it to refuse.
    const { host, saveCardCommissions, toast, settle } = await render();
    const typed = numberBox(rateInput(host));

    typed.clear();
    typed.leave();
    await settle();

    expect(rateInput(host).value).toBe('');
    expect(host.textContent).toContain('cardCommission.instalments is required');

    saveButton(host).click();
    await settle();

    expect(saveCardCommissions).not.toHaveBeenCalled();
    expect(toast.error).toHaveBeenCalledExactlyOnceWith(
      'Garanti · cardCommission.instalments is required',
    );
  });

  it('saves the rate typed, and says nothing over a sheet in order', async () => {
    const { host, saveCardCommissions, toast, settle } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('12.5');
    typed.leave();
    await settle();
    expect(host.textContent).not.toContain('<= 99.99');

    saveButton(host).click();
    await settle();

    expect(toast.error).not.toHaveBeenCalled();
    expect(saveCardCommissions).toHaveBeenCalledExactlyOnceWith({
      sheets: [
        {
          vaultId: 9,
          rows: [
            { instalments: 1, rate: 1.5 },
            { instalments: 6, rate: 12.5 },
          ],
        },
      ],
    });
  });

  it('takes the ceiling itself', async () => {
    const { host, saveCardCommissions, settle } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('99.99');
    typed.leave();
    await settle();
    saveButton(host).click();
    await settle();

    expect(saveCardCommissions).toHaveBeenCalledOnce();
    expect(saveCardCommissions.mock.calls[0][0].sheets[0].rows[1].rate).toBe(99.99);
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    const { host, saveCardCommissions, settle } = await render();
    const typed = numberBox(rateInput(host));

    typed.type('-5');
    typed.leave();
    await settle();
    saveButton(host).click();
    await settle();

    expect(saveCardCommissions.mock.calls[0][0].sheets[0].rows[1].rate).toBe(5);
  });
});
