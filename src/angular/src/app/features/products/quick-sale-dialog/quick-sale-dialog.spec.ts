import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CompleteSaleDocumentCommand,
  CounterpartyOptionDto,
  LinkedAnswer,
  RateLockDto,
  VaultSummaryDto,
} from '@core/api/models';
import { ProductsService } from '@core/api/products/products.service';
import { SalesService } from '@core/api/sales/sales.service';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { LookupData } from '@core/data/lookup-data';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import type { IdentificationDemand } from '@shared/compliance/identification';
import type { IdentificationFlow } from '@shared/compliance/identification-flow';
import { IdentificationPrompt } from '@shared/compliance/identification-prompt/identification-prompt';
import { numberBox } from '@shared/forms/number-box-testing';
import { BELOW_COST, type BelowCostLine } from '@shared/pricing';
import { RATE_LOCK_EXPIRED } from '@shared/pricing/rate-lock';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, Subject, throwError, type Observable } from 'rxjs';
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

/** What the seller types for the piece, and what it cost the tenant: 838,84 under. */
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

/** A second drawer in the same store — the back-room safe the seller can also sell through. */
const BACK: VaultSummaryDto = { ...KASA, id: 4, name: 'Arka Kasa', isStoreDefault: false };

/** This device's remembered drawer — a pick writes it, as the real one does. */
function rememberedDrawer() {
  const id = signal<number | null>(null);
  return { id, remember: (vaultId: number | null) => id.set(vaultId) };
}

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

/** The server no longer knows the lock the fiş was sent on: it restarted, or its count ran out first. */
const lockGone = (): Observable<number> =>
  throwError(() => new HttpErrorResponse({ status: 409, error: { code: RATE_LOCK_EXPIRED } }));

/** A refusal the server gives with a code — and the identification the counter must answer, when it carries one. */
const refusedWith =
  (code: string, identification?: IdentificationDemand) => (): Observable<number> =>
    throwError(() => new HttpErrorResponse({ status: 409, error: { code, identification } }));

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

const identificationRequired = refusedWith('Identification.Required', DEMAND);
const linkedQuestion = refusedWith('Identification.LinkedQuestion', {
  ...DEMAND,
  reason: 'Linked',
});
const approvalRequired = refusedWith('Approval.Required');

/** A customer the seller picked — only the id is read here. */
const CUSTOMER = { id: 5, name: 'Ahmet Örnek' } as unknown as CounterpartyOptionDto;

/** A cash fiş for `price`, as far as this spec reads one — the typed price unless another is named. */
const fis = (acceptLoss: boolean, rateLockId: string, price = PRICE) => ({
  acceptLoss,
  rateLockId,
  price,
  cash: price,
});

/** The piece's live price on the first lock the dialog opens, and on the one after it. */
const LIVE_PRICE = 21_233.14;
const LIVE_PRICE_MOVED = 21_240.02;

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  saleForm: FieldTree<{ salePrice: number | null }>;
  belowCost(): readonly BelowCostLine[] | null;
  acceptLoss(): void;
  fillLivePrice(): Promise<void>;
  fetchingPrice(): boolean;
  priceNoticeText(): string | null;
  identification: IdentificationFlow;
  customer: { set(customer: CounterpartyOptionDto | null): void };
  approvalHeld(): boolean;
  vaultId(): number | null;
  chooseDrawer(vaultId: number | null): void;
}

/** The identification prompt the dialog draws, answered the way its two dialogs answer it. */
interface PromptSeams {
  onIdentified(verificationId: number): void;
  onLinkedAnswer(answer: LinkedAnswer): void;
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

  /**
   * What the piece costs on each lock, as "anlık fiyat" reads it — swapped by a test. The first lock
   * prices it at {@link LIVE_PRICE} and every later one at {@link LIVE_PRICE_MOVED}. Null is the
   * server's own answer for a piece nothing prices on that lock.
   */
  let livePriceOn: (rateLockId: string) => Observable<{ price: number | null }>;

  beforeEach(() => {
    livePriceOn = (rateLockId) =>
      of({ price: rateLockId === 'lock-1' ? LIVE_PRICE : LIVE_PRICE_MOVED });
  });

  /** The drawers the seller works — the store's kasa alone, unless a test gives more. */
  let myVaults: VaultSummaryDto[];

  beforeEach(() => {
    myVaults = [KASA];
  });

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
    const getProductById = vi.fn((_id: number, { rateLockId }: { rateLockId: string }) =>
      livePriceOn(rateLockId),
    );

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused price is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
        { provide: SalesService, useValue: { completeSale } as unknown as SalesService },
        {
          provide: ValuationsService,
          useValue: { openRateLock } as unknown as ValuationsService,
        },
        // Read by "anlık fiyat" alone: a typed price is never read back from the server.
        { provide: ProductsService, useValue: { getProductById } as unknown as ProductsService },
        {
          provide: VaultsService,
          useValue: { getMyVaults: () => of(myVaults) } as unknown as VaultsService,
        },
        { provide: CounterpartiesService, useValue: { searchCounterparties: () => of([]) } },
        { provide: LookupData, useValue: { preferredCurrency: signal('TRY') } },
        // Remembers for real: the pick writing it is what once started the choice over.
        { provide: RememberedDrawer, useValue: rememberedDrawer() },
        { provide: ToastHelper, useValue: { success: vi.fn() } },
      ],
    });

    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    const flush = async (ms = 0) => {
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };
    fixture.detectChanges();
    await flush();

    const dialog = fixture.debugElement.query(By.directive(QuickSaleDialog))
      .componentInstance as unknown as DialogSeams;
    const prompt = fixture.debugElement.query(By.directive(IdentificationPrompt))
      .componentInstance as unknown as PromptSeams;

    return {
      host: fixture.componentInstance,
      dialog,
      prompt,
      flush,
      /** The page the dialog sits on is left: the dialog goes with it. */
      leave: () => fixture.destroy(),
      openRateLock,
      /** The figure in the price box. */
      box: () => dialog.saleForm.salePrice().value(),
      /** Types the price and presses "Nakit Sat". */
      sell: async () => {
        dialog.saleForm.salePrice().value.set(PRICE);
        await submit(dialog.saleForm);
        await flush();
      },
      /** Presses "Nakit Sat" on whatever the box holds. */
      press: async () => {
        await submit(dialog.saleForm);
        await flush();
      },
      /** Taps "anlık fiyat" and waits for its answer. */
      tapLivePrice: async () => {
        await dialog.fillLivePrice();
        await flush();
      },
      /** Every command that went out, whole — for what the four fields below do not say. */
      commands: () => completeSale.mock.calls.map(([command]) => command),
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

  /**
   * Picking a drawer also remembers it for next time — and that write must not start the choice over:
   * the dialog fell back to the store's kasa while its select still showed the pick, and the fiş went
   * out on the kasa.
   */
  it('sells through the drawer the seller picked, not the store kasa it started on', async () => {
    myVaults = [KASA, BACK];
    const { dialog, sell, commands, flush } = await open(sold);
    expect(dialog.vaultId()).toBe(KASA.id);

    dialog.chooseDrawer(BACK.id);
    await flush();
    await sell();

    expect(dialog.vaultId()).toBe(BACK.id);
    expect(commands()[0].vaultId).toBe(BACK.id);
  });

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

  it('closes the question when the server refuses the lock the yes was sent on', async () => {
    // The lock is live by this device's count, so the yes goes out on it — and the server, which
    // restarted or counted faster, no longer knows it. Nothing was written.
    const { dialog, flush, sell, press, sent, openRateLock } = await open(
      belowCost,
      lockGone,
      sold,
    );

    await sell();
    expect(dialog.belowCost()).toHaveLength(1);

    dialog.acceptLoss();
    await flush();

    expect(sent()).toEqual([fis(false, 'lock-1'), fis(true, 'lock-1')]);
    // The rate the owner said yes at is gone, and the question went with it.
    expect(dialog.belowCost()).toBeNull();
    // A new lock is taken at once, for the next press to be sealed on.
    expect(openRateLock).toHaveBeenCalledTimes(2);

    // The next press is a plain one, on the new lock: no loss agreed to, the typed price as it was.
    await press();

    expect(sent()).toEqual([fis(false, 'lock-1'), fis(true, 'lock-1'), fis(false, 'lock-2')]);
    expect(openRateLock).toHaveBeenCalledTimes(2);
  });

  describe('a customer who must be identified', () => {
    /** The identification the three-way command carries, whatever else it says. */
    const identified = (command: CompleteSaleDocumentCommand) => ({
      identityVerificationId: command.identityVerificationId,
      linkedAnswer: command.linkedAnswer,
    });

    it('is asked for their identity, and the same fiş goes again with the verification', async () => {
      const { dialog, prompt, flush, sell, commands } = await open(identificationRequired, sold);
      dialog.customer.set(CUSTOMER);

      await sell();

      // Nothing was written, and the dialog that asks is up.
      expect(dialog.identification.ask()?.kind).toBe('identify');
      expect(commands().map(identified)).toEqual([
        { identityVerificationId: null, linkedAnswer: null },
      ]);

      prompt.onIdentified(77);
      await flush();

      expect(commands().map(identified)).toEqual([
        { identityVerificationId: null, linkedAnswer: null },
        { identityVerificationId: 77, linkedAnswer: null },
      ]);
      expect(dialog.identification.ask()).toBeNull();
    });

    it('resends "not linked" without a verification', async () => {
      const { dialog, prompt, flush, sell, commands } = await open(linkedQuestion, sold);
      dialog.customer.set(CUSTOMER);

      await sell();
      expect(dialog.identification.ask()?.kind).toBe('linked');

      prompt.onLinkedAnswer('NotLinked');
      await flush();

      expect(commands().map(identified)).toEqual([
        { identityVerificationId: null, linkedAnswer: null },
        { identityVerificationId: null, linkedAnswer: 'NotLinked' },
      ]);
    });

    it('goes on to the identity when the seller says "linked", and sends nothing yet', async () => {
      const { dialog, prompt, flush, sell, commands } = await open(linkedQuestion, sold);
      dialog.customer.set(CUSTOMER);

      await sell();
      prompt.onLinkedAnswer('Linked');
      await flush();

      expect(commands()).toHaveLength(1);
      expect(dialog.identification.ask()?.kind).toBe('identify');

      prompt.onIdentified(77);
      await flush();

      expect(commands().map(identified)[1]).toEqual({
        identityVerificationId: 77,
        linkedAnswer: 'Linked',
      });
    });

    it('is not asked again for the loss question that follows — the verification is kept', async () => {
      const { dialog, prompt, flush, sell, commands } = await open(
        identificationRequired,
        belowCost,
        sold,
      );
      dialog.customer.set(CUSTOMER);

      await sell();
      prompt.onIdentified(77);
      await flush();
      expect(dialog.belowCost()).toHaveLength(1);

      dialog.acceptLoss();
      await flush();

      const last = commands().at(-1)!;
      expect(last.acceptLoss).toBe(true);
      expect(last.identityVerificationId).toBe(77);
    });

    it('forgets "not linked" when the price changes — it answered a question about another sum', async () => {
      const { dialog, prompt, flush, sell, press, commands } = await open(
        linkedQuestion,
        belowCost,
        sold,
      );
      dialog.customer.set(CUSTOMER);

      await sell();
      prompt.onLinkedAnswer('NotLinked');
      await flush();
      expect(commands().at(-1)!.linkedAnswer).toBe('NotLinked');

      dialog.saleForm.salePrice().value.set(PRICE + 500);
      await flush();
      await press();

      expect(commands().at(-1)!.linkedAnswer).toBeNull();
    });

    it('drops the verification when another customer is picked', async () => {
      // Identified, then refused for another reason: the dialog is still open when the customer changes.
      const { dialog, prompt, flush, sell, press, commands } = await open(
        identificationRequired,
        belowCost,
        sold,
      );
      dialog.customer.set(CUSTOMER);

      await sell();
      prompt.onIdentified(77);
      await flush();

      dialog.customer.set({ ...CUSTOMER, id: 6 });
      await press();

      expect(commands().at(-1)!.identityVerificationId).toBeNull();
    });

    it('says the owner must approve the customer first, and sends nothing more', async () => {
      const { dialog, sell, commands } = await open(approvalRequired);
      dialog.customer.set(CUSTOMER);

      await sell();

      expect(dialog.approvalHeld()).toBe(true);
      expect(dialog.identification.ask()).toBeNull();
      expect(commands()).toHaveLength(1);
    });
  });

  describe('a price the dialog suggested', () => {
    it('is not sold once it has moved on a new lock: the box takes the new figure and says so', async () => {
      const { dialog, flush, box, press, tapLivePrice, sent, openRateLock } = await open(sold);

      await tapLivePrice();
      expect(box()).toBe(LIVE_PRICE);

      // Ten minutes with the figure in the box: the lock behind it has run out.
      await flush(LIFETIME_MS);
      await press();

      // Read again on the new lock, and it moved. Nothing went out at either figure.
      expect(openRateLock).toHaveBeenCalledTimes(2);
      expect(sent()).toEqual([]);
      expect(box()).toBe(LIVE_PRICE_MOVED);
      expect(dialog.priceNoticeText()).toContain('productDetail.quickSale.priceRenewed');

      // The seller has seen it and presses again: sold at the new figure, on the lock it was read on.
      await press();

      expect(sent()).toEqual([fis(false, 'lock-2', LIVE_PRICE_MOVED)]);
      expect(openRateLock).toHaveBeenCalledTimes(2);
    });

    it('drops its notice the moment the seller writes another figure in the box', async () => {
      // "Anlık fiyat artık ₺21.240,02" under a box that now holds ₺21.000 is about a figure that
      // is no longer there.
      const { dialog, flush, press, tapLivePrice } = await open(sold);
      await tapLivePrice();
      await flush(LIFETIME_MS);
      await press();
      expect(dialog.priceNoticeText()).not.toBeNull();

      dialog.saleForm.salePrice().value.set(21_000);
      await flush();

      expect(dialog.priceNoticeText()).toBeNull();
    });

    it('drops the notice that nothing prices the piece once the seller types a price', async () => {
      livePriceOn = () => of({ price: null });
      const { dialog, flush, box, tapLivePrice } = await open(sold);

      await tapLivePrice();
      expect(box()).toBeNull();
      expect(dialog.priceNoticeText()).toContain('productDetail.quickSale.priceUnavailable');

      dialog.saleForm.salePrice().value.set(PRICE);
      await flush();

      expect(dialog.priceNoticeText()).toBeNull();
    });
  });

  describe('the price box while something is in flight', () => {
    /** The price box as PrimeNG drew it. */
    const priceInput = () => document.querySelector<HTMLInputElement>('#salePrice')!;

    /** "Nakit Sat", as the dialog's footer drew it — outside the form, tied to it by `form=`. */
    const sellButton = () =>
      document.querySelector<HTMLButtonElement>('button[form="quickSaleForm"]')!;

    /**
     * Whether the seller is kept out of the box right now — asked of the field and of the input
     * PrimeNG drew for it, which have to agree: a field read-only in the form over an input that
     * still takes keys would be no lock at all.
     *
     * <p>Read-only, and never disabled: a disabled input drops the focus, and on a phone the
     * keyboard goes with it.</p>
     */
    const boxLocked = (dialog: DialogSeams) => {
      const field = dialog.saleForm.salePrice();
      const input = priceInput();

      expect(input).not.toBeNull();
      expect(input.readOnly).toBe(field.readonly());
      expect(field.disabled()).toBe(false);
      expect(input.disabled).toBe(false);

      return field.readonly();
    };

    /** An "anlık" read held back until the test lets it land. */
    function heldRead() {
      const reading = new Subject<{ price: number }>();
      livePriceOn = () => reading;

      return (price: number) => {
        reading.next({ price });
        reading.complete();
      };
    }

    it('sends nothing when "Nakit Sat" is pressed on an empty box while the live price is being read', async () => {
      // A read-only box is not validated, so nothing would say "zorunludur": the press has to be
      // refused outright, or a fiş with no price goes out and the server answers 400.
      const land = heldRead();
      const { dialog, flush, box, sent } = await open(sold);

      const tap = dialog.fillLivePrice();
      await flush();

      // Neither door is open: the button is greyed, and the form's own submit — Enter in the box —
      // sends nothing either.
      sellButton().click();
      await flush();
      await submit(dialog.saleForm);
      await flush();

      expect(sent()).toEqual([]);
      expect(sellButton().disabled).toBe(true);

      land(LIVE_PRICE);
      await tap;
      await flush();

      expect(box()).toBe(LIVE_PRICE);
      expect(sellButton().disabled).toBe(false);
    });

    it('sends nothing on a typed figure pressed while the live price is being read, and then sells at the figure on screen', async () => {
      // The typed figure would have gone out while the live price landed over it: a sale completed
      // at one amount under a box showing another.
      const land = heldRead();
      const { dialog, flush, box, sent, openRateLock } = await open(sold);

      dialog.saleForm.salePrice().value.set(PRICE);
      await flush();

      const tap = dialog.fillLivePrice();
      await flush();

      sellButton().click();
      await flush();
      await submit(dialog.saleForm);
      await flush();

      expect(sent()).toEqual([]);
      expect(sellButton().disabled).toBe(true);
      expect(box()).toBe(PRICE);

      land(LIVE_PRICE);
      await tap;
      await flush();

      // The read has landed: the box shows the live price, and that is what the press sells at.
      expect(box()).toBe(LIVE_PRICE);
      expect(priceInput().value).toContain('21,233.14');

      sellButton().click();
      await flush();

      expect(sent()).toEqual([fis(false, 'lock-1', LIVE_PRICE)]);
      expect(openRateLock).toHaveBeenCalledOnce();
    });

    it('stays the focused element, read-only and never disabled, while the live price is being read', async () => {
      // Disabled, the box lost its focus on every "anlık" tap — and on a phone, its keyboard.
      const land = heldRead();
      const { dialog, flush } = await open(sold);

      priceInput().focus();
      expect(document.activeElement).toBe(priceInput());

      const tap = dialog.fillLivePrice();
      await flush();

      expect(priceInput().readOnly).toBe(true);
      expect(priceInput().disabled).toBe(false);
      expect(dialog.saleForm.salePrice().disabled()).toBe(false);
      expect(document.activeElement).toBe(priceInput());

      land(LIVE_PRICE);
      await tap;
      await flush();

      expect(priceInput().readOnly).toBe(false);
      expect(document.activeElement).toBe(priceInput());
    });

    it('cannot be typed in while the live price is being read, and can again once it has landed', async () => {
      // The figure on its way would land over whatever was typed meanwhile.
      const reading = new Subject<{ price: number }>();
      livePriceOn = () => reading;
      const { dialog, flush, box } = await open(sold);
      expect(boxLocked(dialog)).toBe(false);

      const tap = dialog.fillLivePrice();
      await flush();
      expect(boxLocked(dialog)).toBe(true);

      reading.next({ price: LIVE_PRICE });
      reading.complete();
      await tap;
      await flush();

      expect(boxLocked(dialog)).toBe(false);
      expect(box()).toBe(LIVE_PRICE);
    });

    it('cannot be typed in while a fiş is on its way, so the amount sent is the amount on screen', async () => {
      const sending = new Subject<number>();
      const { dialog, flush } = await open(() => sending);

      dialog.saleForm.salePrice().value.set(PRICE);
      const pressed = submit(dialog.saleForm);
      await flush();
      expect(boxLocked(dialog)).toBe(true);

      sending.error(new HttpErrorResponse({ status: 500 }));
      await pressed;
      await flush();

      // Refused, and the seller is back at the box.
      expect(boxLocked(dialog)).toBe(false);
    });
  });

  /**
   * The price typed through the box PrimeNG draws, not written to the field. A bound handed to
   * that box is a clamp: as focus leaves it, and on Enter, a figure outside the bound becomes the
   * bound and the form is told the bound. Here that was a piece sold for ₺0,01 by a seller who
   * typed 0, and for ₺9.999.999,99 by one whose finger slipped a digit — a fiş, not a basket line.
   */
  describe('a price typed in the box itself', () => {
    /** The price box as PrimeNG drew it. */
    const priceInput = () => document.querySelector<HTMLInputElement>('#salePrice')!;

    /** "Nakit Sat", as the dialog's footer drew it — outside the form, tied to it by `form=`. */
    const sellButton = () =>
      document.querySelector<HTMLButtonElement>('button[form="quickSaleForm"]')!;

    const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

    /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
    const ENDINGS = [
      ['the tap on "Nakit Sat"', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    it.each(ENDINGS)('sells nothing at a price of nothing, on %s', async (_, ending) => {
      const { flush, box, sent } = await open(sold);
      const typed = numberBox(priceInput());

      typed.type('0');
      typed[ending]();
      sellButton().click();
      await flush();

      expect(sent()).toEqual([]);
      // Still what the seller typed: the box has not turned it into the least it would take.
      expect(box()).toBe(0);
      expect(priceInput().value).toMatch(/\b0\.00$/);
      expect(dialogText()).toContain('productDetail.quickSale.priceLabel >= 0.01');
    });

    it('sells at the figure typed', async () => {
      const { flush, sent } = await open(sold);
      const typed = numberBox(priceInput());

      typed.type('14000');
      typed.leave();
      sellButton().click();
      await flush();

      expect(sent()).toEqual([fis(false, 'lock-1')]);
    });

    it('still keeps a minus sign out of the box', async () => {
      const { box } = await open(sold);

      numberBox(priceInput()).type('-5');

      expect(box()).toBe(5);
    });

    it.each(ENDINGS)(
      'sells nothing at a price over the most a fiş takes, on %s',
      async (_, ending) => {
        const { flush, box, sent } = await open(sold);
        const typed = numberBox(priceInput());

        typed.type('99999999');
        typed[ending]();
        sellButton().click();
        await flush();

        expect(sent()).toEqual([]);
        // Still what the seller typed: the box has not turned it into the most it would take.
        expect(box()).toBe(99_999_999);
        expect(priceInput().value).toMatch(/\b99,999,999\.00$/);
        expect(dialogText()).toContain('productDetail.quickSale.priceLabel <= 9,999,999.99');
      },
    );
  });

  describe('a tap on "anlık fiyat" that outlives its opening', () => {
    /** A read per lock, each held back until the test lets it land. */
    function heldReads() {
      const reads = new Map<string, Subject<{ price: number }>>();
      livePriceOn = (rateLockId) => {
        const read = new Subject<{ price: number }>();
        reads.set(rateLockId, read);
        return read;
      };

      return (rateLockId: string, price: number) => {
        reads.get(rateLockId)!.next({ price });
        reads.get(rateLockId)!.complete();
      };
    }

    it('does not leave the next opening spinning', async () => {
      heldReads();
      const { host, dialog, flush } = await open(sold);

      void dialog.fillLivePrice();
      await flush();
      expect(dialog.fetchingPrice()).toBe(true);

      // Closed with the read still out, and opened again: a new opening, with nothing in flight.
      host.open.set(false);
      await flush();
      host.open.set(true);
      await flush();

      expect(dialog.fetchingPrice()).toBe(false);
    });

    it('does not stop the spinner of a tap the next opening has in flight', async () => {
      const land = heldReads();
      const { host, dialog, flush, box } = await open(sold);

      const stale = dialog.fillLivePrice();
      await flush();

      host.open.set(false);
      await flush();
      host.open.set(true);
      await flush();

      const current = dialog.fillLivePrice();
      await flush();
      expect(dialog.fetchingPrice()).toBe(true);

      // The first opening's read lands at last. It is dropped — and the tap this opening is
      // waiting on is still out, so its button must go on saying so.
      land('lock-1', LIVE_PRICE);
      await stale;
      await flush();

      expect(box()).toBeNull();
      expect(dialog.fetchingPrice()).toBe(true);

      land('lock-2', LIVE_PRICE_MOVED);
      await current;
      await flush();

      expect(dialog.fetchingPrice()).toBe(false);
      expect(box()).toBe(LIVE_PRICE_MOVED);
    });

    it('leaves the next opening its lock: the fiş is sealed on the one its price was read on', async () => {
      const land = heldReads();
      const { host, dialog, flush, box, sent, openRateLock } = await open(sold);

      const stale = dialog.fillLivePrice();
      await flush();

      host.open.set(false);
      await flush();
      host.open.set(true);
      await flush();

      // This opening's own tap: a lock of its own, and its price read on it.
      const current = dialog.fillLivePrice();
      await flush();
      land('lock-2', LIVE_PRICE_MOVED);
      await current;
      await flush();
      expect(box()).toBe(LIVE_PRICE_MOVED);

      // The first opening's read lands at last. The lock in hand is this opening's, and the stale
      // answer gave it up: the next press took a third lock and read the price all over again.
      land('lock-1', LIVE_PRICE);
      await stale;
      await flush();

      // Not awaited before the count is read: with the lock gone the press waits on a read of its own.
      const pressed = submit(dialog.saleForm);
      await flush();

      expect(openRateLock).toHaveBeenCalledTimes(2);

      await pressed;
      await flush();

      expect(sent()).toEqual([fis(false, 'lock-2', LIVE_PRICE_MOVED)]);
    });

    it('still gives up a lock that lands after the dialog has closed for good', async () => {
      // The one thing a stale answer does go on doing. An open that lands after the close is handed
      // on by the holder as a live lock nobody asked for, and the next opening's typed price would
      // be sealed at a rate from before it opened.
      const opens: Subject<RateLockDto>[] = [];
      const { host, dialog, flush, sell, sent, openRateLock } = await open(sold);
      openRateLock.mockImplementation(() => {
        const opening = new Subject<RateLockDto>();
        opens.push(opening);
        return opening;
      });
      const landLock = (index: number) => {
        opens[index].next({
          id: `late-${index + 1}`,
          expiresAt: '2026-10-04T09:10:00Z',
          lifetimeSeconds: LIFETIME_MS / 1_000,
        });
        opens[index].complete();
      };

      const stale = dialog.fillLivePrice();
      await flush();

      host.open.set(false);
      await flush();

      // The tap's lock lands with the dialog closed. The holder does not hold it — it was released
      // at the close — and opens another for whoever is still waiting.
      landLock(0);
      await flush();
      landLock(1);
      await stale;
      await flush();

      host.open.set(true);
      await flush();

      // The next opening starts with no lock in hand: its typed price takes one of its own.
      const pressed = sell();
      await flush();

      expect(openRateLock).toHaveBeenCalledTimes(3);

      landLock(2);
      await pressed;

      expect(sent()).toEqual([fis(false, 'late-3')]);
    });

    it('opens no second lock when the page is left with the tap’s own still on its way', async () => {
      // Not a close: there is no next opening for a lock to belong to. The holder is ended with
      // the dialog. Released instead, it took the late answer for a closed opening's and opened
      // another lock — from a screen that was gone, for a dialog nobody could press.
      const opens: Subject<RateLockDto>[] = [];
      const { dialog, flush, leave, openRateLock } = await open(sold);
      openRateLock.mockImplementation(() => {
        const opening = new Subject<RateLockDto>();
        opens.push(opening);
        return opening;
      });

      void dialog.fillLivePrice();
      await flush();
      expect(opens).toHaveLength(1);

      leave();
      opens[0].next({
        id: 'late-1',
        expiresAt: '2026-10-04T09:10:00Z',
        lifetimeSeconds: LIFETIME_MS / 1_000,
      });
      opens[0].complete();
      await vi.advanceTimersByTimeAsync(0);

      expect(opens).toHaveLength(1);
      // The count the holder would have started on a lock it held.
      expect(vi.getTimerCount()).toBe(0);
    });
  });
});
