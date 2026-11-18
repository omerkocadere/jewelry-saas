import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { CancelStockPurchaseCommand, StockPurchaseDto } from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { NavigationStore, SessionStore } from '@core/state';
import { ConfirmDialogHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { StockPurchaseDetail } from './stock-purchase-detail';

/** The two worked examples on one purchase: 1.200 g of 14 ayar at 40 milyem, and again at 3 dollars. */
const PURCHASE: StockPurchaseDto = {
  id: 418,
  number: 'A418',
  status: 'Completed',
  occurredAt: '2026-10-05T09:30:00Z',
  counterpartyId: 42,
  counterpartyName: 'Usta Atölye',
  storeId: 1,
  vaultId: 7,
  vaultName: 'Mal Kasası',
  notes: 'Cuma teslimatı',
  recordedByFullName: 'Ayşe Demir',
  cancelledAt: null,
  cancelledByFullName: null,
  grams: 2400,
  fineGrams: 1404,
  lines: [
    {
      id: 1,
      purity: '14K',
      grams: 1200,
      pieceCount: 12,
      labourRate: 0.04,
      labourUnit: 'PureGoldGram',
      fineGrams: 702,
      labourAmount: 48,
      description: 'bilezik',
    },
    {
      id: 2,
      purity: '14K',
      grams: 1200,
      pieceCount: null,
      labourRate: 2.4975,
      labourUnit: 'USD',
      fineGrams: 702,
      labourAmount: 2997,
      description: null,
    },
  ],
  debts: [
    { unit: 'PureGoldGram', amount: 1452 },
    { unit: 'USD', amount: 2997 },
  ],
  // Paid past the debt: the workshop now owes the tenant 250 grams of has. The amount above is the
  // purchase's and does not move; this is the account's.
  counterpartyBalances: [{ unit: 'PureGoldGram', balance: 250 }],
};

type ConfirmCancel = ConfirmDialogHelper['confirmCancel'];

async function render({
  read = (() => of(PURCHASE)) as () => Observable<StockPurchaseDto>,
  canManageStore = true,
  mobile = false,
} = {}) {
  const getStockPurchaseById = vi.fn<(id: number) => Observable<StockPurchaseDto>>(read);
  const cancelStockPurchase = vi.fn<
    (id: number, command: CancelStockPurchaseCommand) => Observable<void>
  >(() => of(undefined));
  const confirmCancel = vi.fn<ConfirmCancel>();

  await TestBed.configureTestingModule({
    imports: [StockPurchaseDetail],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The words a figure is spelled with; every other key reads back as itself.
      provideTranslocoTesting({
        'fineUnit.PureGoldGram': 'has',
        'valuable.grams': 'g',
        'common.pieceUnit': 'pcs',
        'stockPurchase.labourInMilyem': '{{milyem}} milyem',
        'stockPurchase.labourPerGram': '{{rate}} / g',
      }),
      {
        provide: StockPurchasesService,
        useValue: { getStockPurchaseById, cancelStockPurchase },
      },
      { provide: SessionStore, useValue: { canManageStore: signal(canManageStore) } },
      { provide: NavigationStore, useValue: { isMobile: signal(mobile) } },
      { provide: ConfirmDialogHelper, useValue: { confirmCancel } },
    ],
  }).compileComponents();

  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(StockPurchaseDetail);
  // As the router hands it over: a string.
  fixture.componentRef.setInput('id', '418');

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const el = fixture.nativeElement as HTMLElement;
  const cancelButton = () =>
    [...el.querySelectorAll<HTMLButtonElement>('button')].find((button) =>
      button.textContent?.includes('stockPurchase.cancelTitle'),
    );

  return { el, settle, cancelButton, getStockPurchaseById, cancelStockPurchase, confirmCancel };
}

describe('StockPurchaseDetail', () => {
  it('reads the purchase the route names', async () => {
    const { el, getStockPurchaseById } = await render();

    expect(getStockPurchaseById.mock.calls[0][0]).toBe(418);
    expect(el.textContent).toContain('A418');
    expect(el.textContent).toContain('Mal Kasası · Ayşe Demir');
    expect(el.textContent).toContain('Cuma teslimatı');
  });

  it('links the supplier to their card, whose ledger is the statement', async () => {
    const { el } = await render();
    const link = [...el.querySelectorAll('a')].find((a) => a.textContent?.includes('Usta Atölye'));

    expect(link?.getAttribute('href')).toBe('/counterparties/42');
  });

  it('prints a line’s labour the way it was quoted: whole milyem, or money a gram at its four decimals', async () => {
    const { el } = await render();
    const [milyem, dollars] = [...el.querySelectorAll('tbody tr')].map(
      (row) => row.textContent ?? '',
    );

    expect(milyem).toContain('14K (585)');
    expect(milyem).toContain('1,200.00 g');
    expect(milyem).toContain('40 milyem');
    expect(milyem).toContain('702.00 has');
    // Labour quoted in milyem came to has.
    expect(milyem).toContain('48.00 has');
    expect(milyem).toContain('bilezik');

    expect(dollars).toContain('$2.4975 / g');
    expect(dollars).toContain('$2,997.00');
  });

  it('prints the same lines on a phone, with the count and the note on a line of their own', async () => {
    const { el } = await render({ mobile: true });
    const lines = [...el.querySelectorAll('p-card ul li')].map((li) => li.textContent ?? '');

    expect(el.querySelector('table')).toBeNull();
    expect(lines).toHaveLength(2);
    expect(lines[0]).toContain('40 milyem');
    expect(lines[0]).toContain('12 pcs · bilezik');
    expect(lines[1]).toContain('$2.4975 / g');
  });

  it('names each debt by its register', async () => {
    const { el } = await render();
    const totals = el.querySelector('app-purchase-totals')?.textContent ?? '';

    expect(totals).toContain('2,400.00 g');
    expect(totals).toContain('1,404.00 has');
    expect(totals).toContain('settlementUnit.PureGoldGram');
    expect(totals).toContain('1,452.00 gr');
    expect(totals).toContain('settlementUnit.USD');
    expect(totals).toContain('$2,997.00');
  });

  it('heads what the purchase came to an amount, and shows where the supplier stands apart from it', async () => {
    const { el } = await render();
    const totals = el.querySelector('app-purchase-totals')?.textContent ?? '';

    // The amount is the purchase's: it is still 1.452 grams of has after the payment, and is not
    // headed "debt", which a payment would make untrue.
    expect(totals).toContain('stockPurchase.amount');
    expect(totals).not.toContain('stockPurchase.owes');
    expect(totals).toContain('1,452.00 gr');
    // The account's standing is a section of its own, in words.
    expect(totals).toContain('stockPurchase.standing');
    const standing = el.querySelector('app-counterparty-standing');
    expect(standing?.textContent).toContain('currentAccount.counterpartyOwes');
    expect(standing?.textContent).toContain('250.00 gr');
  });

  it('says a supplier with no open balance is square, rather than leaving the section empty', async () => {
    const { el } = await render({ read: () => of({ ...PURCHASE, counterpartyBalances: [] }) });
    const standing = el.querySelector('app-counterparty-standing');

    expect(standing?.textContent?.trim()).toBe('counterparty.settled');
  });

  it('cancels through the confirm, with the reason that was typed there', async () => {
    const { cancelButton, confirmCancel, cancelStockPurchase, getStockPurchaseById, settle } =
      await render();

    cancelButton()!.click();

    expect(confirmCancel).toHaveBeenCalledOnce();
    const [operation, options] = confirmCancel.mock.calls[0];
    expect(options.reason).toEqual({ label: 'stockPurchase.cancelReason', maxLength: 500 });

    await firstValueFrom(operation('yanlış ayar'));
    expect(cancelStockPurchase).toHaveBeenCalledWith(418, { id: 418, reason: 'yanlış ayar' });

    // Left empty, the reason goes out as null.
    await firstValueFrom(operation(null));
    expect(cancelStockPurchase).toHaveBeenLastCalledWith(418, { id: 418, reason: null });

    // Once it has landed, the purchase is read again.
    options.onSuccess?.();
    await settle();
    expect(getStockPurchaseById).toHaveBeenCalledTimes(2);
  });

  it('offers no cancellation on a purchase already cancelled, and says who took it back', async () => {
    const { el, cancelButton } = await render({
      read: () =>
        of({
          ...PURCHASE,
          status: 'Cancelled',
          cancelledAt: '2026-10-06T08:00:00Z',
          cancelledByFullName: 'Mehmet Kaya',
        }),
    });

    expect(cancelButton()).toBeUndefined();
    expect(el.textContent).toContain('stockPurchase.status.Cancelled');
    expect(el.textContent).toContain('stockPurchase.cancelledOn');
  });

  it('offers no cancellation to an account that cannot manage the store', async () => {
    const { cancelButton } = await render({ canManageStore: false });

    expect(cancelButton()).toBeUndefined();
  });

  it('shows a purchase that is not there as not found, with the way back and no retry', async () => {
    const { el } = await render({
      read: () => throwError(() => new HttpErrorResponse({ status: 404 })),
    });

    expect(el.textContent).toContain('stockPurchase.notFoundTitle');
    expect(el.querySelector('app-empty-state a')?.getAttribute('href')).toBe('/stock-purchases');
    expect(el.querySelector('app-load-error')).toBeNull();
  });

  it('offers a retry for any other failure', async () => {
    let fail = true;
    const { el, settle, getStockPurchaseById } = await render({
      read: () => (fail ? throwError(() => new HttpErrorResponse({ status: 500 })) : of(PURCHASE)),
    });

    expect(el.textContent).toContain('stockPurchase.detailLoadError');
    expect(el.textContent).not.toContain('stockPurchase.notFoundTitle');

    fail = false;
    el.querySelector<HTMLButtonElement>('app-load-error button')!.click();
    await settle();

    expect(getStockPurchaseById).toHaveBeenCalledTimes(2);
    expect(el.textContent).toContain('Usta Atölye');
  });
});
