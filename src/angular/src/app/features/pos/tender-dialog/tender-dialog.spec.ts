import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type { TenderKind } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, NEVER, of } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';
import type { DraftTender } from '../shared/sale-draft';
import { SellerLimits } from '../shared/seller-limits';
import { TenderDialog } from './tender-dialog';

@Component({
  imports: [TenderDialog],
  template: `
    <app-tender-dialog
      [(visible)]="open"
      [tenderKind]="tenderKind"
      currency="TRY"
      rateLockId="lock-1"
      [lockOpening]="false"
      [lockExpired]="false"
      (saved)="saved.push($event)"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
  /** Notes over the counter, in the fiş's own currency: the amount is the whole line. */
  readonly tenderKind: TenderKind = 'Cash';
  readonly saved: DraftTender[] = [];
}

/**
 * The dialog's first spec, and about one thing: a figure typed in its number boxes is saved as it
 * was typed, or refused — never turned into another one.
 *
 * <p>The boxes are PrimeNG's, drawn by `ValuableLineFields`, and a lower bound handed to one is a
 * clamp: as focus leaves, and on Enter, a figure under the bound becomes the bound and the form is
 * told the bound. An amount of 0 became 0,01 and the line was saved — a kuruş taken that nobody
 * typed, on the fiş and in the drawer.</p>
 */
describe('TenderDialog', () => {
  /** The amount box as PrimeNG drew it. */
  const quantityInput = () => document.querySelector<HTMLInputElement>('#tenderQuantity')!;

  /** The dialog's own button, as its footer drew it — outside the form, tied to it by `form=`. */
  const saveButton = () => document.querySelector<HTMLButtonElement>('button[form="tenderForm"]')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  beforeEach(() => {
    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The one sentence read back here: which bound a refused figure is told.
        provideTranslocoTesting({ 'validation.min': '{{field}} >= {{min}}' }),
        // Never asked: a lira on a lira fiş has no rate.
        { provide: ValuationsService, useValue: { valueValuable: () => NEVER } },
        { provide: GoldCoinsService, useValue: { getGoldCoins: () => of([]) } },
        // Fetched with the counter whatever the tender is; a cash line reads neither.
        { provide: BankAccountsService, useValue: { getBankAccounts: () => of([]) } },
        { provide: CardCommissionsService, useValue: { getCardCommissions: () => of([]) } },
        // An owner: no limit to draw, and nothing here is about one.
        { provide: SellerLimits, useValue: { ceilingOver: () => null, floorUnder: () => null } },
      ],
    });
  });

  /** The dialog, open on a new cash line. */
  async function open() {
    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await settle();

    return { host: fixture.componentInstance, settle };
  }

  /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
  const ENDINGS = [
    ['the tap on the button', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  it.each(ENDINGS)('refuses an amount of nothing, on %s', async (_, ending) => {
    const { host, settle } = await open();
    const box = numberBox(quantityInput());

    box.type('0');
    box[ending]();
    saveButton().click();
    await settle();

    expect(host.saved).toEqual([]);
    expect(host.open()).toBe(true);
    // Still what the seller typed: the box has not turned it into the least it would take.
    expect(quantityInput().value).toBe('₺0.00');
    expect(dialogText()).toContain('vault.quantity >= 0.01');
  });

  it('saves the amount typed, as typed', async () => {
    const { host, settle } = await open();
    const box = numberBox(quantityInput());

    box.type('250');
    box.leave();
    saveButton().click();
    await settle();

    expect(host.saved).toHaveLength(1);
    expect(host.saved[0]).toMatchObject({
      tenderKind: 'Cash',
      currency: 'TRY',
      quantity: 250,
      price: 1,
    });
    expect(host.open()).toBe(false);
  });

  it('still keeps a minus sign out of the box', async () => {
    await open();

    numberBox(quantityInput()).type('-5');

    expect(quantityInput().value).toBe('₺5.00');
  });
});
