import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { CustomersService } from '@core/api/customers/customers.service';
import type { CompleteSaleDocumentCommand, RateLockDto, VaultSummaryDto } from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { BELOW_COST, type BelowCostLine } from '@shared/pricing';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { QuickSaleDialog } from './quick-sale-dialog';

@Component({
  imports: [QuickSaleDialog],
  template: `
    <app-quick-sale-dialog
      [(visible)]="open"
      [productId]="7"
      [storeId]="1"
      productLabel="YZK-00007"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
}

/** Ten minutes, as the server grants them — by the end of which this device has counted a lock out. */
const LIFETIME_MS = 600_000;

/** What the seller types for the piece, and what it cost the shop: 838,84 under. */
const PRICE = 14_000;
const COST = 14_838.84;

/** The one drawer the seller works in the piece's store, so the dialog has nothing to ask. */
const KASA: VaultSummaryDto = {
  id: 3,
  name: 'Avcılar Kasası',
  code: null,
  kind: 'Drawer',
  currency: null,
  storeId: 1,
  storeName: 'Avcılar',
  isActive: true,
  isStoreDefault: true,
  holdings: [],
  totalPureGold: 0,
  isTotalPureGoldComplete: true,
  totalPureSilver: 0,
  isTotalPureSilverComplete: true,
  rates: [],
};

/** The fiş is written: the server answers with its id. */
const sold = (): Observable<number> => of(41);

/** The server's refusal of a sale under cost, as the client receives it: its code and the losing line. */
const belowCost = (): Observable<number> =>
  throwError(
    () =>
      new HttpErrorResponse({
        status: 409,
        error: {
          code: BELOW_COST,
          losses: [{ side: 'Item', index: 0, agreed: PRICE, crossed: COST }],
        },
      }),
  );

/** A cash fiş for the typed price, as far as this spec reads one. */
const fis = (acceptLoss: boolean, rateLockId: string) => ({
  acceptLoss,
  rateLockId,
  price: PRICE,
  cash: PRICE,
});

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  saleForm: FieldTree<{ salePrice: number | null }>;
  belowCost(): readonly BelowCostLine[] | null;
  acceptLoss(): void;
}

/**
 * The dialog's first spec, and about one thing: what a fiş sent from here says about a loss, and on
 * which rate lock.
 *
 * <p>The rule is `lossAnswer`, pinned on its own in `live-price.spec.ts`. Here it is the dialog that
 * is held to it: the lock a loss was asked on is remembered, the owner's "yes" goes out on that lock
 * and no other, and a "yes" given after that lock lapsed closes the question and sends the fiş again
 * without it — at the price in the box, on a new lock — so the server asks again.</p>
 */
describe('QuickSaleDialog', () => {
  // The lock is counted out on this device's clock, so the clock is the test's to move.
  beforeEach(() => vi.useFakeTimers());

  afterEach(() => vi.useRealTimers());

  /** The dialog, open, on a server that hands out lock-1, lock-2, … and answers each fiş in turn. */
  async function open(...answers: (() => Observable<number>)[]) {
    let opened = 0;
    const openRateLock = vi.fn(() =>
      of<RateLockDto>({
        id: `lock-${++opened}`,
        expiresAt: '2026-10-04T09:10:00Z',
        lifetimeSeconds: LIFETIME_MS / 1_000,
      }),
    );
    const completeSale = vi.fn<(command: CompleteSaleDocumentCommand) => Observable<number>>(() =>
      answers.shift()!(),
    );

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: SalesService, useValue: { completeSale } as unknown as SalesService },
        {
          provide: ValuationsService,
          useValue: { openRateLock } as unknown as ValuationsService,
        },
        // A typed price is never read back from the server.
        { provide: ProductsService, useValue: {} },
        {
          provide: VaultsService,
          useValue: { getMyVaults: () => of([KASA]) } as unknown as VaultsService,
        },
        { provide: CustomersService, useValue: { searchCustomers: () => of([]) } },
        { provide: LookupData, useValue: { preferredCurrency: signal('TRY') } },
        { provide: RememberedDrawer, useValue: { id: signal(null), remember: vi.fn() } },
        { provide: ToastHelper, useValue: { success: vi.fn() } },
      ],
    });

    const fixture = TestBed.createComponent(HostComponent);
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await flush();

    const dialog = fixture.debugElement.query(By.directive(QuickSaleDialog))
      .componentInstance as unknown as DialogSeams;

    return {
      dialog,
      flush,
      openRateLock,
      /** Types the price and presses "Nakit Sat". */
      sell: async () => {
        dialog.saleForm.salePrice().value.set(PRICE);
        await submit(dialog.saleForm);
        await flush();
      },
      /** Every fiş that went out, in order: its word on the loss, its lock and its money. */
      sent: () =>
        completeSale.mock.calls.map(([command]) => ({
          acceptLoss: command.acceptLoss,
          rateLockId: command.rateLockId,
          price: command.items[0].price,
          cash: command.tenders[0].quantity,
        })),
    };
  }

  it('sends a typed price plainly, on the lock the dialog opened for it', async () => {
    const { dialog, sell, sent, openRateLock } = await open(sold);

    await sell();

    expect(sent()).toEqual([fis(false, 'lock-1')]);
    expect(openRateLock).toHaveBeenCalledOnce();
    expect(dialog.belowCost()).toBeNull();
  });

  it('sends the owner’s yes on the lock the loss was asked on', async () => {
    const { dialog, flush, sell, sent, openRateLock } = await open(belowCost, sold);

    await sell();
    expect(dialog.belowCost()).toHaveLength(1);

    dialog.acceptLoss();
    await flush();

    expect(sent()).toEqual([fis(false, 'lock-1'), fis(true, 'lock-1')]);
    expect(openRateLock).toHaveBeenCalledOnce();
  });

  it('asks again, plainly and on a new lock, when the yes comes after that lock has lapsed', async () => {
    const { dialog, flush, sell, sent, openRateLock } = await open(belowCost, belowCost, sold);

    await sell();
    expect(dialog.belowCost()).toHaveLength(1);

    // Ten minutes at the loss card.
    await flush(LIFETIME_MS);

    dialog.acceptLoss();
    // Read as the button is pressed: the resend is refused again and opens a question of its own.
    const question = dialog.belowCost();
    await flush();

    // No loss agreed to, the typed price untouched: the rate the owner said yes at is gone.
    expect(sent()).toEqual([fis(false, 'lock-1'), fis(false, 'lock-2')]);
    expect(question).toBeNull();
    expect(openRateLock).toHaveBeenCalledTimes(2);

    // The server asked again, and that question belongs to the new lock.
    expect(dialog.belowCost()).toHaveLength(1);

    dialog.acceptLoss();
    await flush();

    expect(sent()).toEqual([fis(false, 'lock-1'), fis(false, 'lock-2'), fis(true, 'lock-2')]);
    expect(openRateLock).toHaveBeenCalledTimes(2);
  });
});
