import { Component, isDevMode, signal } from '@angular/core';
import { type ComponentFixture, TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CardCommissionsService } from '@core/api/card-commissions/card-commissions.service';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type {
  BankAccountDto,
  CommissionBearer,
  DisplayCurrency,
  RateLockDto,
  SettlementUnit,
  TenderKind,
  ValuationDto,
  ValueValuableParams,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, NEVER, type Observable, of, Subject } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  SaleDraft,
  tenderValuableKind,
  type DraftItem,
  type DraftTender,
  type LineLock,
} from '../shared/sale-draft';
import { SellerLimits } from '../shared/seller-limits';
import { TenderDialog } from './tender-dialog';

@Component({
  imports: [TenderDialog],
  template: `
    <app-tender-dialog
      [(visible)]="open"
      [tenderKind]="tenderKind()"
      currency="TRY"
      [lock]="lock"
      (saved)="saved.push($event)"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
  /** Notes over the counter, in the fiş's own currency: the amount is the whole line. */
  readonly tenderKind = signal<TenderKind>('Cash');
  /** The basket's live lock, or null while it has none. */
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
  readonly saved: DraftTender[] = [];
  /** How many times the dialog has asked the till for a lock. */
  lockAsks = 0;
}

/** What the server answers when it is asked for a rate lock — swapped by a test. */
let openLock: () => Promise<RateLockDto>;

/** How many locks the server has handed out: lock-1, lock-2, … */
let lockOpens = 0;

/**
 * "Havale" as the till hosts it: on a basket of its own, shown the lock the basket says a line
 * dialog is shown — which is also where its quote's ask is heard — and its saved line landing
 * there. Each binding and each handler is `PosScreen`'s own, less the words it says.
 */
@Component({
  imports: [TenderDialog],
  template: `
    <app-tender-dialog
      [visible]="open()"
      (visibleChange)="closeTenderEdit($event)"
      tenderKind="BankTransfer"
      currency="TRY"
      [lock]="draft.lineLock"
      (saved)="draft.addTender($event)"
    />
  `,
})
class TillHostComponent {
  readonly open = signal(false);

  /** `PosScreen.closeTenderEdit`: every way out of the dialog, and where the basket is told. */
  closeTenderEdit(open: boolean): void {
    if (open) return;

    this.open.set(false);
    this.draft.lineClosed();
  }

  readonly draft = new SaleDraft(
    signal<DisplayCurrency>('TRY').asReadonly(),
    () => [],
    () => openLock(),
  );

  /** The basket's own answer to a quote that asks for a lock — `LineLock.need` ends here. */
  private readonly asks = vi.spyOn(this.draft, 'lockForOpenLine');

  /** How many times the dialog's quote has asked the till for a lock. */
  get lockAsks(): number {
    return this.asks.mock.calls.length;
  }

  /** "Havale" pressed — `PosScreen.openTenderEdit`, for a new line nothing names. */
  pressTransfer(): void {
    void this.draft.lockForLine(tenderValuableKind('BankTransfer'), null).catch(() => undefined);
    this.open.set(true);
  }
}

/** A ring already in the basket, priced on the basket's lock when it was scanned. */
const RING: DraftItem = {
  productId: 7,
  kind: null,
  currency: null,
  purity: null,
  goldCoinId: null,
  quantity: 1,
  basis: 'PerUnit',
  price: 21_233.14,
  labelPrice: 21_233.14,
  productKind: 'Gold',
  description: null,
  label: 'YZK-00007',
};

/** A dollar, as a lock that quotes it answers. */
const DOLLAR: ValuationDto = { unitPrice: 40, amount: 40, pureGoldGrams: 0, rateUsed: 40 };

/** The server's answer when nothing quotes the valuable: no price, and no failure. */
const UNQUOTED: ValuationDto = { unitPrice: null, amount: null, pureGoldGrams: 0, rateUsed: null };

/** The tenant's one terminal: named for the seller, so a card line has only its terms left to ask. */
const POS: BankAccountDto = {
  id: 12,
  name: 'Garanti POS',
  iban: null,
  currency: 'TRY',
  isActive: true,
};

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  tenderForm: FieldTree<{
    commissionBearer: CommissionBearer | null;
    currency: SettlementUnit;
    settlementVaultId: number | null;
  }>;
  /** Whether it is on screen. Written by the dialog itself as it closes, whichever way it is left. */
  visible: { set(open: boolean): void };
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
  /** The tenant's bank accounts, as the dialog fetches them. None, unless a test names one. */
  let accounts: BankAccountDto[];

  /** How that list arrives: at once, unless a test holds it back. */
  let accountList: () => Observable<BankAccountDto[]>;

  /** What each quote is answered with. Never, unless a test says. */
  let valuation: (query: ValueValuableParams) => Observable<ValuationDto>;

  /** Every question put to the valuation endpoint, in order. */
  let quoted: ValueValuableParams[];

  /** The amount box as PrimeNG drew it. */
  const quantityInput = () => document.querySelector<HTMLInputElement>('#tenderQuantity')!;

  /** The unit price box — drawn for anything that is not money in the fiş's own currency. */
  const priceInput = () => document.querySelector<HTMLInputElement>('#tenderPrice')!;

  /** The commission rate box, drawn once a card line knows its terminal. */
  const rateInput = () => document.querySelector<HTMLInputElement>('#tenderCommissionRate')!;

  /** The dialog's own button, as its footer drew it — outside the form, tied to it by `form=`. */
  const saveButton = () => document.querySelector<HTMLButtonElement>('button[form="tenderForm"]')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  beforeEach(() => {
    accounts = [];
    accountList = () => of(accounts);
    valuation = () => NEVER;
    quoted = [];
    lockOpens = 0;
    openLock = async () => ({
      id: `lock-${++lockOpens}`,
      expiresAt: '2026-10-05T09:10:00Z',
      lifetimeSeconds: 600,
    });

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused figure is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
        // Asked nothing for a lira on a lira fiş, which has no rate.
        {
          provide: ValuationsService,
          useValue: {
            valueValuable: (query: ValueValuableParams) => {
              quoted.push(query);
              return valuation(query);
            },
          },
        },
        { provide: GoldCoinsService, useValue: { getGoldCoins: () => of([]) } },
        // Fetched with the counter whatever the tender is; a cash line reads neither. No terminal
        // has a commission sheet here, so a card's rate is the seller's to type.
        { provide: BankAccountsService, useValue: { getBankAccounts: () => accountList() } },
        { provide: CardCommissionsService, useValue: { getCardCommissions: () => of([]) } },
        // An owner: no limit to draw, and nothing here is about one.
        { provide: SellerLimits, useValue: { ceilingOver: () => null, floorUnder: () => null } },
      ],
    });
  });

  /**
   * The dialog, open on a new cash line — or on whatever `arrange` put in front of it.
   *
   * <p>`wait` is what a settle waits on between its two draws: the app going stable, unless a test
   * is holding a list back — a request still out keeps the app from ever being stable, and that
   * test waits a turn instead.</p>
   */
  async function open(
    arrange: (host: HostComponent) => void = () => undefined,
    wait: (fixture: ComponentFixture<HostComponent>) => Promise<unknown> = (fixture) =>
      fixture.whenStable(),
  ) {
    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    arrange(fixture.componentInstance);
    const settle = async () => {
      fixture.detectChanges();
      await wait(fixture);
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

  /**
   * The dialog on the basket itself. What is pinned is which lock a line's price is read on: the
   * basket's own under lines, and over an empty basket only one this dialog asked for.
   */
  describe('at the till, on the basket’s lock', () => {
    let fixture: ComponentFixture<TillHostComponent>;

    // The basket goes with its screen, and the count of its lock with it — and a clock a test set
    // goes back to the real one.
    afterEach(() => {
      fixture.componentInstance.draft.rateLock.end();
      vi.useRealTimers();
    });

    /** The till, with no dialog open yet. */
    async function till() {
      await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

      fixture = TestBed.createComponent(TillHostComponent);
      const settle = async () => {
        fixture.detectChanges();
        await fixture.whenStable();
        // The basket's lock is a promise of its own, not a task the fixture waits on.
        await new Promise((resolve) => setTimeout(resolve));
        fixture.detectChanges();
        await fixture.whenStable();
        fixture.detectChanges();
      };
      await settle();

      const dialog = fixture.debugElement.query(By.directive(TenderDialog))
        .componentInstance as unknown as DialogSeams;

      return { host: fixture.componentInstance, dialog, settle };
    }

    /**
     * "Havale" pressed over an empty basket that still holds the lock of a tray opened and shut —
     * live, minutes old, and never priced on — and then turned to dollars. `sinceTheTray` is what
     * happens between the tray and the press: a test that counts those minutes moves its clock.
     */
    async function transferTurnedToDollars(sinceTheTray: () => void = () => undefined) {
      const opened = await till();
      const abandoned = await opened.host.draft.lockForPricing();
      sinceTheTray();

      opened.host.pressTransfer();
      await opened.settle();

      // A wire in lira shows no price: nothing is asked, of the server or of the till.
      expect(lockOpens).toBe(1);
      expect(opened.host.lockAsks).toBe(0);
      expect(quoted).toEqual([]);

      opened.dialog.tenderForm.currency().value.set('USD');
      await opened.settle();

      return { ...opened, abandoned };
    }

    it('takes a new lock as a wire opened on lira is turned to dollars, and prices it on that one alone', async () => {
      // Shown the lock left behind, its quote found one live, asked for none, and the saved line
      // began the basket on a rate up to ten minutes old.
      valuation = () => of(DOLLAR);

      const { host } = await transferTurnedToDollars();

      expect(host.lockAsks).toBe(1);
      expect(lockOpens).toBe(2);
      expect(quoted.map((query) => query.RateLockId)).toEqual(['lock-2']);
      expect(priceInput().value).toBe('₺40.00');
    });

    it('saves that line labelled on the new lock, and begins the basket with the whole of that lock’s time', async () => {
      // The same flow, followed through the save. The tray's lock is nine minutes old as the wire
      // is turned to dollars, and the dollar has moved since. Priced on that lock, the line would
      // leave labelled at the old figure, and the basket would begin on a lock with under a
      // minute left on its clock.
      const TRAY_OPENED_AT = Date.parse('2026-10-05T09:00:00Z');
      const NINE_MINUTES_MS = 9 * 60_000;
      /** The holder's own count: ten minutes, less its five-second margin. */
      const HELD_FOR_MS = 595_000;
      /** What the tray's lock would answer for a dollar: the rate of nine minutes ago. */
      const DOLLAR_THEN: ValuationDto = {
        ...DOLLAR,
        unitPrice: 39.5,
        amount: 39.5,
        rateUsed: 39.5,
      };

      // Only the clock is faked: the fixture's own waits go on running on real timers.
      vi.useFakeTimers({ toFake: ['Date'] });
      vi.setSystemTime(TRAY_OPENED_AT);
      valuation = (query) => of(query.RateLockId === 'lock-2' ? DOLLAR : DOLLAR_THEN);
      accounts = [POS];

      const { host, settle, abandoned } = await transferTurnedToDollars(() =>
        vi.setSystemTime(TRAY_OPENED_AT + NINE_MINUTES_MS),
      );
      const amount = numberBox(quantityInput());
      amount.type('100');
      amount.leave();
      saveButton().click();
      await settle();

      expect(host.draft.tenders()).toHaveLength(1);
      expect(host.draft.tenders()[0]).toMatchObject({
        tenderKind: 'BankTransfer',
        currency: 'USD',
        quantity: 100,
        price: 40,
        // The new lock's figure: what a renewal will measure this line against.
        labelPrice: 40,
      });
      // A labelled first line takes no lock of its own: the one it was read on is the basket's.
      expect(lockOpens).toBe(2);
      expect(host.draft.pricedOnHeldLock(abandoned)).toBe(false);
      expect(host.draft.rateLock.liveId()).toBe('lock-2');
      // And its time is counted from the moment this dialog asked for it, not from the tray's.
      expect(host.draft.rateLock.deadline()).toBe(TRAY_OPENED_AT + NINE_MINUTES_MS + HELD_FOR_MS);
    });

    it('takes no further lock for another currency picked in the same opening', async () => {
      valuation = () => of(DOLLAR);
      const { host, dialog, settle } = await transferTurnedToDollars();

      dialog.tenderForm.currency().value.set('EUR');
      await settle();

      expect(host.lockAsks).toBe(1);
      expect(lockOpens).toBe(2);
      expect(quoted.map((query) => [query.Currency, query.RateLockId])).toEqual([
        ['USD', 'lock-2'],
        ['EUR', 'lock-2'],
      ]);
    });

    it('shows the lock a cancelled wire asked for to nothing that opens after it, however it is opened', async () => {
      // The basket's own rule, with no opener's help. The first wire took a lock and was
      // cancelled; that lock is live and nobody's. The second is put on screen without the basket
      // being told a thing: shown that lock, it would ask for none and price its line on it.
      valuation = () => of(DOLLAR);
      const { host, dialog, settle } = await transferTurnedToDollars();
      expect(quoted.map((query) => query.RateLockId)).toEqual(['lock-2']);

      // Cancelled — the dialog closing itself, as it does whichever way it is left.
      dialog.visible.set(false);
      await settle();
      expect(host.open()).toBe(false);
      expect(host.draft.rateLock.liveId()).toBe('lock-2');

      // Opened again by something that asks the basket for no line's lock.
      host.open.set(true);
      await settle();
      dialog.tenderForm.currency().value.set('USD');
      await settle();

      expect(host.lockAsks).toBe(2);
      expect(lockOpens).toBe(3);
      expect(quoted.map((query) => query.RateLockId)).toEqual(['lock-2', 'lock-3']);
    });

    it('asks for no lock under lines, and is priced on the basket’s own', async () => {
      valuation = () => of(DOLLAR);
      const { host, dialog, settle } = await till();
      await host.draft.lockForPricing();
      host.draft.addItem(RING);

      host.pressTransfer();
      await settle();
      dialog.tenderForm.currency().value.set('USD');
      await settle();

      expect(host.lockAsks).toBe(0);
      expect(lockOpens).toBe(1);
      expect(quoted.map((query) => query.RateLockId)).toEqual(['lock-1']);
    });

    it('lands a dollar wire nothing quotes, its price typed by hand, on the lock this dialog took', async () => {
      // The twin of the first: the line carries no label, so the basket keeps a live lock as the
      // one its dialog asked for. It has to be that one.
      valuation = () => of(UNQUOTED);
      accounts = [POS];
      const { host, settle, abandoned } = await transferTurnedToDollars();
      expect(dialogText()).toContain('sale.noQuote');

      const amount = numberBox(quantityInput());
      amount.type('100');
      amount.leave();
      const price = numberBox(priceInput());
      price.type('40');
      price.leave();
      saveButton().click();
      await settle();

      expect(host.draft.tenders()).toHaveLength(1);
      expect(host.draft.tenders()[0]).toMatchObject({
        tenderKind: 'BankTransfer',
        currency: 'USD',
        quantity: 100,
        price: 40,
        labelPrice: null,
      });
      expect(host.draft.pricedOnHeldLock(abandoned)).toBe(false);
      expect(host.draft.rateLock.liveId()).toBe('lock-2');
      expect(lockOpens).toBe(2);
    });

    /** The retry the failed price line offers, or null while it offers none. */
    const retry = () =>
      document.querySelector<HTMLButtonElement>('[role="dialog"] app-load-error button');

    it('says a lock that would not open as a price that could not be read, and asks for the lock again on its retry', async () => {
      // The connection is down as "Havale" is turned to dollars. No quote is sent without a lock,
      // so it is the lock that fails — and "Kur yok — fiyatı elle girin" there told the seller to
      // type what one more ask would have read for them.
      valuation = () => of(DOLLAR);
      const online = openLock;
      openLock = () => Promise.reject(new Error('offline'));
      const { host, dialog, settle } = await till();
      host.pressTransfer();
      await settle();

      dialog.tenderForm.currency().value.set('USD');
      await settle();

      expect(host.lockAsks).toBe(1);
      expect(dialogText()).toContain('sale.quoteFailed');
      expect(dialogText()).not.toContain('sale.noQuote');
      expect(retry()).not.toBeNull();
      expect(quoted).toEqual([]);
      // The box is still the seller's to type in.
      expect(priceInput().disabled).toBe(false);

      openLock = online;
      retry()!.click();
      await settle();

      // One more ask of the till, one lock, and the price read on it.
      expect(host.lockAsks).toBe(2);
      expect(lockOpens).toBe(1);
      expect(quoted.map((query) => query.RateLockId)).toEqual(['lock-1']);
      expect(retry()).toBeNull();
      expect(dialogText()).toContain('sale.marketRate');
      expect(priceInput().value).toBe('₺40.00');
      expect(priceInput().disabled).toBe(false);
    });

    /**
     * Watches the page from here on: whether an element matching `selector` is ever added to it,
     * however briefly — one drawn in a pass and withdrawn in the next of the same tick included.
     */
    function everDrawn(selector: string): () => boolean {
      const observer = new MutationObserver(() => undefined);
      observer.observe(document.body, { childList: true, subtree: true });

      return () => {
        const added = observer.takeRecords().flatMap((record) => [...record.addedNodes]);
        observer.disconnect();

        return added.some(
          (node) =>
            node instanceof Element &&
            (node.matches(selector) || node.querySelector(selector) !== null),
        );
      };
    }

    it('never draws that failure for the moment between its quote asking for the lock and the lock being on its way', async () => {
      // The quote asks from an effect, and for that pass there is a price wanted and no lock. The
      // failure is a notice that fades as it leaves: drawn then and withdrawn a pass later, it was
      // on screen, fading, every time a wire was turned to dollars.
      openLock = () => new Promise<RateLockDto>(() => undefined);
      const { host, dialog, settle } = await till();
      host.pressTransfer();
      await settle();
      const failureDrawn = everDrawn('app-load-error');

      dialog.tenderForm.currency().value.set('USD');
      fixture.detectChanges();

      expect(host.lockAsks).toBe(1);
      expect(failureDrawn()).toBe(false);
      expect(dialogText()).toContain('sale.quoting');
    });

    it('says the rate is being fetched in the very pass its quote asks for the lock: no error, and never "Kur yok"', async () => {
      // The ask is made from an effect while the dialog is being checked, and the basket answers
      // by writing the very signal the dialog reads its wait from. In a development build a
      // binding that had changed after it was checked would throw from this tick; and a tick that
      // ended on "Kur yok — fiyatı elle girin" would be a frame of it on screen.
      expect(isDevMode()).toBe(true);
      // The lock never lands here: what is looked at is the wait for it.
      openLock = () => new Promise<RateLockDto>(() => undefined);
      const { host, dialog, settle } = await till();
      host.pressTransfer();
      await settle();

      dialog.tenderForm.currency().value.set('USD');

      // One tick, as the app runs one.
      expect(() => fixture.detectChanges()).not.toThrow();
      expect(host.draft.rateLock.opening()).toBe(true);
      expect(dialogText()).toContain('sale.quoting');
      expect(dialogText()).not.toContain('sale.noQuote');

      await fixture.whenStable();
      fixture.detectChanges();

      expect(dialogText()).toContain('sale.quoting');
      expect(dialogText()).not.toContain('sale.noQuote');
    });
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
      // Clamped, the line was saved at 99,99 % — a rate nobody typed, taken off what the tenant is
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

  describe('the tenant’s only terminal', () => {
    it('is named on a line already begun when the list lands late, and nothing typed is lost', async () => {
      // A cold till: "Kart" pressed in its first second, the account list still on its way.
      const late = new Subject<BankAccountDto[]>();
      accountList = () => late;
      const { dialog, settle } = await open(
        (h) => h.tenderKind.set('CreditCard'),
        () => new Promise((turn) => setTimeout(turn)),
      );

      const amount = numberBox(quantityInput());
      amount.type('1000');
      amount.leave();
      await settle();
      // Nothing is claimed about the card while the list is out.
      expect(rateInput()).toBeNull();

      late.next([POS]);
      late.complete();
      await settle();

      // The line was not started over for the list: the amount stands, and the terminal is in.
      expect(quantityInput().value).toBe('₺1,000.00');
      expect(dialog.tenderForm.settlementVaultId().value()).toBe(POS.id);
      // Straight to its terms: there is one terminal, so there was never a question to ask.
      expect(rateInput()).not.toBeNull();
      expect(dialogText()).not.toContain('sale.chooseTerminalFirst');
    });
  });
});
