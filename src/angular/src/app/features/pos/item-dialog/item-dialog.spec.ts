import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type { SettlementUnit, ValuableKind, ValuationDto } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import type { ValuableStock } from '@shared/valuables/valuable';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, NEVER, type Observable, of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';
import type { DraftItem, LineLock } from '../shared/sale-draft';
import { SellerLimits } from '../shared/seller-limits';
import { ItemDialog } from './item-dialog';

@Component({
  imports: [ItemDialog],
  template: `
    <app-item-dialog
      [(visible)]="open"
      [kind]="kind()"
      currency="TRY"
      [stock]="stock"
      [lock]="lock"
      (saved)="saved.push($event)"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
  /** Notes handed out as change: money in the fiş's own currency, so the amount is the whole line. */
  readonly kind = signal<ValuableKind>('Cash');
  /**
   * The basket's lock. Null is one that would not open: nothing is asked, the price line says it
   * could not be read, and the seller may still type the price.
   */
  readonly rateLockId = signal<string | null>('lock-1');
  /**
   * The lock as the till hands it down: that id, with none on its way and none run out — and the
   * basket's two ears, of which these count the asks. What a refusal does is `valuable-quote`'s
   * to pin.
   */
  readonly lock: LineLock = {
    id: this.rateLockId,
    opening: signal(false),
    expired: signal(false),
    need: () => void this.lockAsks++,
    refuse: () => undefined,
  };
  /** A drawer with plenty in it: nothing here is about the cap. */
  readonly stock: ValuableStock = { quantityOf: () => 1_000_000 };
  readonly saved: DraftItem[] = [];
  /** How many times the dialog has asked the till for a lock. */
  lockAsks = 0;
}

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  itemForm: FieldTree<{ currency: SettlementUnit }>;
}

/**
 * The dialog's first spec, and about one thing: a figure typed in its number boxes is saved as it
 * was typed, or refused — never turned into another one.
 *
 * <p>The boxes are PrimeNG's, drawn by `ValuableLineFields`, and a bound handed to one is a clamp:
 * as focus leaves, and on Enter, a figure outside the bound becomes the bound and the form is told
 * the bound. A quantity of 0 became 0,01 and the line was saved — 0,01 of a çeyrek, or a kuruş of
 * change, that nobody typed; a unit price typed past the most a line may be was saved at the
 * most.</p>
 */
describe('ItemDialog', () => {
  /** What a quote is answered with. Never, unless a test says: a lira on a lira fiş asks nothing. */
  let valuation: () => Observable<ValuationDto>;

  /** The amount box as PrimeNG drew it. */
  const quantityInput = () => document.querySelector<HTMLInputElement>('#saleItemQuantity')!;

  /** The unit price box — drawn for anything that is not money in the fiş's own currency. */
  const priceInput = () => document.querySelector<HTMLInputElement>('#saleItemPrice')!;

  /** The dialog's own button, as its footer drew it — outside the form, tied to it by `form=`. */
  const saveButton = () =>
    document.querySelector<HTMLButtonElement>('button[form="saleItemForm"]')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  beforeEach(() => {
    valuation = () => NEVER;

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused figure is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
        { provide: ValuationsService, useValue: { valueValuable: () => valuation() } },
        { provide: GoldCoinsService, useValue: { getGoldCoins: () => of([]) } },
        // An owner: no limit to draw, and nothing here is about one.
        { provide: SellerLimits, useValue: { ceilingOver: () => null, floorUnder: () => null } },
      ],
    });
  });

  /** The dialog, open on a new line of change — or on whatever `arrange` put in front of it. */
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

    const dialog = fixture.debugElement.query(By.directive(ItemDialog))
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
    expect(host.saved[0]).toMatchObject({ kind: 'Cash', currency: 'TRY', quantity: 250, price: 1 });
    expect(host.open()).toBe(false);
  });

  it('still keeps a minus sign out of the box', async () => {
    await open();

    numberBox(quantityInput()).type('-5');

    expect(quantityInput().value).toBe('₺5.00');
  });

  it('takes no lock for change in the fiş’s own money, and asks for one as it is turned to dollars', async () => {
    // Change counted out in lira has no rate, so its dialog asks the till for nothing — until the
    // seller picks a currency that has one.
    const { host, dialog, settle } = await open((h) => h.rateLockId.set(null));

    expect(host.lockAsks).toBe(0);

    dialog.itemForm.currency().value.set('USD');
    await settle();

    expect(host.lockAsks).toBe(1);
  });

  it('says a price that could not be read with its retry, never "Kur yok", and prices the line when the retry lands', async () => {
    // A gram of bullion on a live lock, and the connection drops under its one ask. "Kur yok —
    // fiyatı elle girin" there told the seller to do what a second ask would have done for them.
    valuation = () => throwError(() => new Error('the connection dropped'));
    const { settle } = await open((h) => h.kind.set('Gold'));

    const retry = () =>
      document.querySelector<HTMLButtonElement>('[role="dialog"] app-load-error button');

    expect(dialogText()).toContain('sale.quoteFailed');
    expect(dialogText()).not.toContain('sale.noQuote');
    expect(retry()).not.toBeNull();
    // The box is still the seller's to type in.
    expect(priceInput()).not.toBeNull();

    valuation = () => of({ unitPrice: 6_400, amount: 6_400, pureGoldGrams: 1, rateUsed: 6_400 });
    retry()!.click();
    await settle();

    expect(retry()).toBeNull();
    expect(dialogText()).not.toContain('sale.quoteFailed');
    expect(dialogText()).toContain('sale.marketRate');
    expect(priceInput().value).toBe('₺6,400.00');
  });

  it('says a lock that would not open as a price that could not be read, and asks the till for it again on the retry', async () => {
    // A gram of bullion with no lock to ask its price on and none coming: the open failed. Not
    // "Kur yok — fiyatı elle girin" — no server has said that nothing quotes it.
    const { host, settle } = await open((h) => {
      h.kind.set('Gold');
      h.rateLockId.set(null);
    });

    const retry = () =>
      document.querySelector<HTMLButtonElement>('[role="dialog"] app-load-error button');

    expect(host.lockAsks).toBe(1);
    expect(dialogText()).toContain('sale.quoteFailed');
    expect(dialogText()).not.toContain('sale.noQuote');
    // The box is still the seller's to type in.
    expect(priceInput().disabled).toBe(false);

    retry()!.click();
    await settle();

    expect(host.lockAsks).toBe(2);

    // The till's lock lands: the price is asked on it, and the line is priced.
    valuation = () => of({ unitPrice: 6_400, amount: 6_400, pureGoldGrams: 1, rateUsed: 6_400 });
    host.rateLockId.set('lock-2');
    await settle();

    expect(retry()).toBeNull();
    expect(dialogText()).toContain('sale.marketRate');
    expect(priceInput().value).toBe('₺6,400.00');
  });

  it.each(ENDINGS)('refuses a unit price over the most a line may be, on %s', async (_, ending) => {
    // A gram of bullion whose lock would not open: nothing to quote on, so the price is typed by
    // hand. Clamped, 99.999.999 became a line at 9.999.999,99 — a price nobody typed.
    const { host, settle } = await open((h) => {
      h.kind.set('Gold');
      h.rateLockId.set(null);
    });
    const quantity = numberBox(quantityInput());
    quantity.type('1');
    quantity.leave();
    const box = numberBox(priceInput());

    box.type('99999999');
    box[ending]();
    saveButton().click();
    await settle();

    expect(host.saved).toEqual([]);
    expect(host.open()).toBe(true);
    // Still what the seller typed: the box has not turned it into the most it would take.
    expect(priceInput().value).toBe('₺99,999,999.00');
    expect(dialogText()).toContain('sale.unitPrice <= 9,999,999.99');
  });
});
