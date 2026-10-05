import { Component, isDevMode, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type {
  BankAccountDto,
  CommissionBearer,
  RateLockDto,
  SettlementUnit,
  TenderKind,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { RateLockHolder } from '@shared/pricing/rate-lock';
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
      [tenderKind]="tenderKind()"
      currency="TRY"
      [rateLockId]="rateLockId()"
      [lockOpening]="false"
      [lockExpired]="false"
      (saved)="saved.push($event)"
      (lockNeeded)="lockAsks = lockAsks + 1"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
  /** Notes over the counter, in the fiş's own currency: the amount is the whole line. */
  readonly tenderKind = signal<TenderKind>('Cash');
  /** The basket's live lock, or null while it has none. */
  readonly rateLockId = signal<string | null>('lock-1');
  readonly saved: DraftTender[] = [];
  /** How many times the dialog has asked the till for a lock. */
  lockAsks = 0;
}

/**
 * The dialog as the till hosts it: `lockOpening` is bound from the very signal the `lockNeeded`
 * handler writes — the basket's holder, taking a lock.
 */
@Component({
  imports: [TenderDialog],
  template: `
    <app-tender-dialog
      [(visible)]="open"
      tenderKind="BankTransfer"
      currency="TRY"
      [rateLockId]="lock.liveId()"
      [lockOpening]="lock.opening()"
      [lockExpired]="lock.expired()"
      (lockNeeded)="takeLock()"
    />
  `,
})
class TillHostComponent {
  readonly open = signal(true);

  /** The basket's holder. Its open never lands here: what is looked at is the wait for it. */
  readonly lock = new RateLockHolder(() => new Promise<RateLockDto>(() => undefined));

  takeLock(): void {
    void this.lock.renew();
  }
}

/** The shop's one terminal: named for the seller, so a card line has only its terms left to ask. */
const POS: BankAccountDto = {
  id: 12,
  name: 'Garanti POS',
  iban: null,
  currency: 'TRY',
  isActive: true,
};

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  tenderForm: FieldTree<{ commissionBearer: CommissionBearer | null; currency: SettlementUnit }>;
}

/**
 * The dialog's first spec, and about one thing: a figure typed in its number boxes is saved as it
 * was typed, or refused — never turned into another one.
 *
 * <p>The boxes are PrimeNG's — the amount's drawn by `ValuableLineFields`, the commission rate's by
 * the dialog itself — and a bound handed to one is a clamp: as focus leaves, and on Enter, a figure
 * outside the bound becomes the bound and the form is told the bound. An amount of 0 became 0,01
 * and the line was saved — a kuruş taken that nobody typed, on the fiş and in the drawer; a
 * commission typed as 150 was saved as 99,99.</p>
 */
describe('TenderDialog', () => {
  /** The shop's bank accounts, as the dialog fetches them. None, unless a test names one. */
  let accounts: BankAccountDto[];

  /** The amount box as PrimeNG drew it. */
  const quantityInput = () => document.querySelector<HTMLInputElement>('#tenderQuantity')!;

  /** The commission rate box, drawn once a card line knows its terminal. */
  const rateInput = () => document.querySelector<HTMLInputElement>('#tenderCommissionRate')!;

  /** The dialog's own button, as its footer drew it — outside the form, tied to it by `form=`. */
  const saveButton = () => document.querySelector<HTMLButtonElement>('button[form="tenderForm"]')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  beforeEach(() => {
    accounts = [];

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused figure is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
        // Never asked: a lira on a lira fiş has no rate.
        { provide: ValuationsService, useValue: { valueValuable: () => NEVER } },
        { provide: GoldCoinsService, useValue: { getGoldCoins: () => of([]) } },
        // Fetched with the counter whatever the tender is; a cash line reads neither. No terminal
        // has a commission sheet here, so a card's rate is the seller's to type.
        { provide: BankAccountsService, useValue: { getBankAccounts: () => of(accounts) } },
        { provide: CardCommissionsService, useValue: { getCardCommissions: () => of([]) } },
        // An owner: no limit to draw, and nothing here is about one.
        { provide: SellerLimits, useValue: { ceilingOver: () => null, floorUnder: () => null } },
      ],
    });
  });

  /** The dialog, open on a new cash line — or on whatever `arrange` put in front of it. */
  async function open(arrange: (host: HostComponent) => void = () => undefined) {
    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    arrange(fixture.componentInstance);
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
      fixture.detectChanges();
    };
    await settle();

    const dialog = fixture.debugElement.query(By.directive(TenderDialog))
      .componentInstance as unknown as DialogSeams;

    return { host: fixture.componentInstance, dialog, settle };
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

  it.each(ENDINGS)('refuses an amount over the most a line may be, on %s', async (_, ending) => {
    // On a money tender the amount is the line. Clamped, 99.999.999 was taken as 9.999.999,99.
    const { host, settle } = await open();
    const box = numberBox(quantityInput());

    box.type('99999999');
    box[ending]();
    saveButton().click();
    await settle();

    expect(host.saved).toEqual([]);
    expect(host.open()).toBe(true);
    // Still what the seller typed: the box has not turned it into the most it would take.
    expect(quantityInput().value).toBe('₺99,999,999.00');
    expect(dialogText()).toContain('vault.quantity <= 9,999,999.99');
  });

  it('takes no lock for a wire in the fiş’s own money, and asks for one as it is turned to dollars', async () => {
    // "Havale" on a basket with no lock. A lira against a lira has no rate, so the dialog asks the
    // till for nothing — until the seller picks a currency that has one.
    const { host, dialog, settle } = await open((h) => {
      h.tenderKind.set('BankTransfer');
      h.rateLockId.set(null);
    });

    expect(host.lockAsks).toBe(0);

    dialog.tenderForm.currency().value.set('USD');
    await settle();

    expect(host.lockAsks).toBe(1);
  });

  it('says the rate is being fetched in the very pass its quote asks for the lock: no error, and never "Kur yok"', async () => {
    // The ask is made from an effect while the dialog is being checked, and the till answers by
    // writing the signal `lockOpening` was read from earlier in that same pass. In a development
    // build a binding that had changed after it was checked would throw from this tick; and a
    // tick that ended on "Kur yok — fiyatı elle girin" would be a frame of it on screen.
    expect(isDevMode()).toBe(true);
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));
    const fixture = TestBed.createComponent(TillHostComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const dialog = fixture.debugElement.query(By.directive(TenderDialog))
      .componentInstance as unknown as DialogSeams;

    dialog.tenderForm.currency().value.set('USD');

    // One tick, as the app runs one.
    expect(() => fixture.detectChanges()).not.toThrow();
    expect(fixture.componentInstance.lock.opening()).toBe(true);
    expect(dialogText()).toContain('sale.quoting');
    expect(dialogText()).not.toContain('sale.noQuote');

    await fixture.whenStable();
    fixture.detectChanges();

    expect(dialogText()).toContain('sale.quoting');
    expect(dialogText()).not.toContain('sale.noQuote');
  });

  describe('a card’s commission rate', () => {
    /** A card line with its amount and its bearer answered: only the rate is left to type. */
    async function openOnCard() {
      accounts = [POS];
      const opened = await open((h) => h.tenderKind.set('CreditCard'));

      const amount = numberBox(quantityInput());
      amount.type('1000');
      amount.leave();
      // Whose commission it is: a select, and not what this is about.
      opened.dialog.tenderForm.commissionBearer().value.set('Store');
      await opened.settle();

      return opened;
    }

    it.each(ENDINGS)('refuses 150 with its message, on %s', async (_, ending) => {
      // Clamped, the line was saved at 99,99 % — a rate nobody typed, taken off what the shop is
      // left with — and nothing was said.
      const { host, settle } = await openOnCard();
      const box = numberBox(rateInput());

      box.type('150');
      box[ending]();
      saveButton().click();
      await settle();

      expect(host.saved).toEqual([]);
      expect(host.open()).toBe(true);
      expect(rateInput().value).toBe('150.00%');
      expect(dialogText()).toContain('sale.commissionRate <= 99.99');
    });

    it('saves the rate typed, as typed', async () => {
      const { host, settle } = await openOnCard();
      const box = numberBox(rateInput());

      box.type('2.5');
      box.leave();
      saveButton().click();
      await settle();

      expect(host.saved).toHaveLength(1);
      expect(host.saved[0]).toMatchObject({
        tenderKind: 'CreditCard',
        quantity: 1000,
        settlementVaultId: POS.id,
        card: { instalments: 1, commissionRate: 2.5, bearer: 'Store' },
      });
    });

    it('still keeps a minus sign out of the box', async () => {
      await openOnCard();

      numberBox(rateInput()).type('-5');

      expect(rateInput().value).toBe('5.00%');
    });
  });
});
