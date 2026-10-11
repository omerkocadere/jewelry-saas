import { HttpErrorResponse } from '@angular/common/http';
import { signal, type Signal } from '@angular/core';
import type { DisplayCurrency, ProductDto, RateLockDto, VaultSummaryDto } from '@core/api/models';
import { RATE_LOCK_EXPIRED } from '@shared/pricing/rate-lock';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  PieceScanFlow,
  type PieceReader,
  type ScanReports,
  type ScanTill,
  type ScanWaits,
  type UnpricedArrival,
} from './piece-scan-flow';
import { SaleDraft, type DraftItem, type ScannedPiece } from './sale-draft';

/** The holder's own count: ten minutes, less its five-second margin. */
const HELD_FOR_MS = 595_000;

const vault = (id: number, storeId: number, isStoreDefault = false): VaultSummaryDto => ({
  id,
  name: `Vault ${id}`,
  code: null,
  kind: 'Drawer',
  currency: null,
  storeId,
  storeName: `Store ${storeId}`,
  isActive: true,
  isStoreDefault,
  holdings: [],
  totalPureGold: 0,
  isTotalPureGoldComplete: true,
  totalPureSilver: 0,
  isTotalPureSilverComplete: true,
  rates: [],
});

/** Kuyumcukent's kasa: the one drawer of an ordinary counter, in store 1. */
const KASA = vault(19, 1, true);
/** Avcılar's kasa, in store 2. */
const AVCILAR_KASA = vault(18, 2, true);

/** A gold ring in Kuyumcukent, priced on the lock at 21.233,14 — as much of the piece as a scan reads. */
const ring = (over: Partial<ProductDto> = {}): ProductDto =>
  ({
    id: 7,
    code: 'YZK-00007',
    productName: 'Yüzük',
    pricingMode: 'GramBased',
    metalType: 'Gold',
    state: 'Active',
    price: 21_233.14,
    storeId: 1,
    storeName: 'Kuyumcukent',
    ...over,
  }) as ProductDto;

/** That ring as the scan hands it to the basket: everything of its line but the money. */
const RING_PIECE: ScannedPiece = {
  productId: 7,
  kind: null,
  currency: null,
  purity: null,
  goldCoinId: null,
  quantity: 1,
  basis: 'PerUnit',
  productKind: 'Gold',
  description: null,
  label: 'YZK-00007 · Yüzük',
};

/** And as the line it becomes at its label. */
const RING_LINE: DraftItem = { ...RING_PIECE, price: 21_233.14, labelPrice: 21_233.14 };

/** The server's refusal of a lock it no longer knows. */
const lockRefused = () =>
  new HttpErrorResponse({ status: 409, error: { code: RATE_LOCK_EXPIRED } });

/** What a lookup comes to: the piece, or the failure it is rejected with. */
type LookupAnswer = ProductDto | Error | HttpErrorResponse;

/** A piece carries an id; a failure — an `HttpErrorResponse` is no `Error` — does not. */
const isPiece = (answer: LookupAnswer): answer is ProductDto => 'id' in answer;

/** Lets every continuation that is going to run, run. */
const settle = () => vi.advanceTimersByTimeAsync(0);

/**
 * A till over `vaults`, and a scan flow on it. `answers` is what the lookup says of each code — a
 * piece, or a failure — and a test may swap the lookup itself.
 */
function counter(
  answers: Record<string, LookupAnswer> = { 'YZK-00007': ring() },
  vaults: VaultSummaryDto[] = [KASA],
) {
  let opened = 0;

  /** A server handing out lock-1, lock-2, … for ten minutes each. */
  const open = vi.fn(async (): Promise<RateLockDto> => ({
    id: `lock-${++opened}`,
    expiresAt: '2026-10-10T09:10:00Z',
    lifetimeSeconds: 600,
  }));

  const draft = new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => vaults, open);

  /** What was asked of the server, in the order it was asked. */
  const asked: string[] = [];

  const reader = {
    scan: vi.fn(async (code: string, rateLockId: string): Promise<ProductDto> => {
      asked.push(`${code} on ${rateLockId}`);

      const answer = answers[code];
      if (answer === undefined) throw new HttpErrorResponse({ status: 404 });
      if (!isPiece(answer)) throw answer;

      return answer;
    }),
  } satisfies PieceReader;

  const takesNoPiece = signal(false);
  const anyDialogOpen = signal(false);

  /** The price questions the till was asked to put, in order. */
  const priceAsked: UnpricedArrival[] = [];

  const till = {
    // `PosScreen.pricingLock`, less its words: the basket's lock, or null when it may not be had.
    pricingLock: vi.fn(async () => {
      asked.push('lock');

      try {
        return await draft.lockForPricing();
      } catch {
        return null;
      }
    }),
    takesNoPiece,
    anyDialogOpen,
    // The piece's dialog opens: from here a dialog is up, and the basket takes no piece.
    askPrice: vi.fn((arrival: UnpricedArrival) => {
      priceAsked.push(arrival);
      anyDialogOpen.set(true);
      takesNoPiece.set(true);
    }),
    codeAnswered: vi.fn(),
  } satisfies ScanTill;

  /** Whether the till has been left: from then on nothing awaited through it is handed on. */
  const screen = { left: false };

  /** Every wait on a signal that has not been settled yet. */
  const waiting: { condition: Signal<boolean>; over: () => void }[] = [];

  const waits: ScanWaits = {
    whileOnScreen: <T>(answer: Promise<T>) =>
      new Promise<T>((resolve, reject) => {
        answer.then(
          (value) => {
            if (!screen.left) resolve(value);
          },
          (error: unknown) => {
            if (!screen.left) reject(error);
          },
        );
      }),
    whenFalse: (condition) => new Promise<void>((over) => waiting.push({ condition, over })),
  };

  /**
   * One look, as the till's watcher takes one: every wait whose condition does not hold is over.
   * It says the condition did not hold at the look — whoever was waiting reads it again.
   */
  const look = async () => {
    for (const wait of waiting.filter(({ condition }) => !condition())) {
      waiting.splice(waiting.indexOf(wait), 1);
      wait.over();
    }
    await settle();
  };

  /** The dialog closes — saved or not — and the till looks. */
  const closeDialog = async () => {
    anyDialogOpen.set(false);
    takesNoPiece.set(false);
    await look();
  };

  const reports = {
    renewFirst: vi.fn(),
    notFound: vi.fn(),
    failed: vi.fn(),
    refused: vi.fn(),
    wrongKind: vi.fn(),
  } satisfies ScanReports;

  /** Whether anything at all was said to the seller. */
  const said = () => Object.values(reports).some((report) => report.mock.calls.length > 0);

  return {
    draft,
    open,
    asked,
    reader,
    till,
    takesNoPiece,
    anyDialogOpen,
    priceAsked,
    screen,
    waiting,
    look,
    closeDialog,
    reports,
    said,
    flow: new PieceScanFlow(draft, reader, till, waits, reports),
  };
}

/** A scan under way, and whether it has settled — the scanner's queue waits on exactly that. */
function scanning(scan: Promise<void>) {
  const state = { settled: false };
  void scan.then(() => (state.settled = true));

  return state;
}

/** A lookup the test answers when it chooses. */
function heldLookup(reader: ReturnType<typeof counter>['reader']) {
  let answer!: (piece: ProductDto) => void;
  let fail!: (failure: unknown) => void;

  reader.scan.mockImplementationOnce(
    () =>
      new Promise<ProductDto>((resolve, reject) => {
        answer = resolve;
        fail = reject;
      }),
  );

  return {
    answer: (piece: ProductDto) => answer(piece),
    fail: (failure: unknown) => fail(failure),
  };
}

/**
 * A code, from the lock it is priced on to the line it becomes.
 *
 * <p>The rule lived in the till's component, with no spec. What is pinned here is its order — the
 * lock, then the lookup on it, then the basket, and nothing into a basket that is not taking a
 * piece — and every way it ends without a line: each refusal, each failure, and a till that was
 * left meanwhile.</p>
 */
describe('PieceScanFlow', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  describe('the lock, the lookup, then the basket', () => {
    it('asks for the lock first, reads the piece on it, and puts it in at its label', async () => {
      const { flow, draft, asked, till, said } = counter();

      await flow.add('YZK-00007', 'reader');

      expect(asked).toEqual(['lock', 'YZK-00007 on lock-1']);
      expect(draft.items()).toEqual([RING_LINE]);
      expect(draft.rateLock.liveId()).toBe('lock-1');
      expect(draft.vaultId()).toBe(KASA.id);
      // Swept, not typed: there is no code in the box to clear.
      expect(till.codeAnswered).not.toHaveBeenCalled();
      expect(said()).toBe(false);
    });

    it('reads the next piece on the lock the basket already holds', async () => {
      const { flow, draft, asked, open } = counter({
        'YZK-00007': ring(),
        'KLY-00008': ring({ id: 8, code: 'KLY-00008', productName: 'Kolye', price: 9_000 }),
      });

      await flow.add('YZK-00007', 'reader');
      await flow.add('KLY-00008', 'reader');

      expect(asked).toEqual(['lock', 'YZK-00007 on lock-1', 'lock', 'KLY-00008 on lock-1']);
      expect(draft.items()).toHaveLength(2);
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('reads nothing when the lock may not be had: the till has said why, and that is all', async () => {
      // A basket whose lock lapsed under its lines takes no lock until the rate is renewed.
      const { flow, draft, reader, till, said } = counter();
      await draft.lockForPricing();
      draft.addItem(RING_LINE);
      vi.advanceTimersByTime(HELD_FOR_MS);

      await flow.add('KLY-00008', 'typed');

      expect(till.pricingLock).toHaveBeenCalledTimes(1);
      expect(reader.scan).not.toHaveBeenCalled();
      expect(draft.items()).toEqual([RING_LINE]);
      expect(till.codeAnswered).not.toHaveBeenCalled();
      expect(said()).toBe(false);
    });

    it('holds a piece that answers while the basket takes none, and judges it once it does', async () => {
      // A dialog was opened, or "Tamamla" pressed, with the code already on its way.
      const { flow, draft, reader, takesNoPiece, look } = counter();
      takesNoPiece.set(true);

      const scan = scanning(flow.add('YZK-00007', 'reader'));
      await settle();

      // Read, and waiting: the lookup is not what is held back.
      expect(reader.scan).toHaveBeenCalledTimes(1);
      expect(draft.items()).toEqual([]);
      expect(scan.settled).toBe(false);

      takesNoPiece.set(false);
      await look();

      expect(draft.items()).toEqual([RING_LINE]);
      expect(scan.settled).toBe(true);
    });

    it('reads that again after every wait: a look that found the basket free is not a promise it still is', async () => {
      // Two pieces let through by the same closing dialog: the first opens a question of its own,
      // and the second has to find it open.
      const { flow, draft, takesNoPiece, look, waiting } = counter();
      takesNoPiece.set(true);
      const scan = scanning(flow.add('YZK-00007', 'reader'));
      await settle();

      // The look finds it free — and by the time this scan goes on, it no longer is.
      takesNoPiece.set(false);
      const looked = look();
      takesNoPiece.set(true);
      await looked;

      expect(draft.items()).toEqual([]);
      expect(scan.settled).toBe(false);
      expect(waiting).toHaveLength(1);

      takesNoPiece.set(false);
      await look();

      expect(draft.items()).toEqual([RING_LINE]);
      expect(scan.settled).toBe(true);
    });

    it('judges the piece against the basket there is by then: a line that went in meanwhile counts', async () => {
      // The same ring, swept twice a moment apart, with a dialog open over both answers.
      const { flow, draft, takesNoPiece, look, reports } = counter();
      takesNoPiece.set(true);
      void flow.add('YZK-00007', 'reader');
      void flow.add('YZK-00007', 'reader');
      await settle();

      takesNoPiece.set(false);
      await look();

      expect(draft.items()).toEqual([RING_LINE]);
      expect(reports.refused).toHaveBeenCalledExactlyOnceWith('duplicate', ring());
    });
  });

  describe('a basket that left its lock while the price was on its way', () => {
    it('reads the piece once more, on the lock the basket holds now', async () => {
      // The sale before it was completed and the basket reset with this lookup still out.
      const { flow, draft, reader, asked, said } = counter();
      const lookup = heldLookup(reader);
      const scan = scanning(flow.add('YZK-00007', 'reader'));
      await settle();

      draft.reset();
      lookup.answer(ring());
      await settle();

      expect(asked).toEqual(['lock', 'lock', 'YZK-00007 on lock-2']);
      expect(reader.scan).toHaveBeenNthCalledWith(1, 'YZK-00007', 'lock-1');
      expect(reader.scan).toHaveBeenNthCalledWith(2, 'YZK-00007', 'lock-2');
      expect(draft.items()).toEqual([RING_LINE]);
      expect(draft.rateLock.liveId()).toBe('lock-2');
      expect(scan.settled).toBe(true);
      expect(said()).toBe(false);
    });

    it('gives up on a second miss, as a scan that failed: the seller sweeps again', async () => {
      const { flow, draft, reader, reports } = counter();
      // Each read finds the basket gone from its lock by the time it answers.
      reader.scan.mockImplementation(async () => {
        draft.reset();

        return ring();
      });

      await flow.add('YZK-00007', 'reader');

      expect(reader.scan).toHaveBeenCalledTimes(2);
      expect(draft.items()).toEqual([]);
      expect(reports.failed).toHaveBeenCalledExactlyOnceWith('YZK-00007');
      expect(reports.notFound).not.toHaveBeenCalled();
    });
  });

  describe('a piece that was found and may not go on the fiş', () => {
    it('refuses one that is already on it — by the piece, whichever code named it', async () => {
      const again = ring({ code: 'QR-7K2' });
      const { flow, draft, reports, till } = counter({ 'QR-7K2': again });
      await draft.lockForPricing();
      draft.addItem(RING_LINE);

      await flow.add('QR-7K2', 'typed');

      expect(reports.refused).toHaveBeenCalledExactlyOnceWith('duplicate', again);
      expect(draft.items()).toEqual([RING_LINE]);
      // The code stays in the box: nothing answered it.
      expect(till.codeAnswered).not.toHaveBeenCalled();
    });

    it.each(['Draft', 'Archived', 'Deleted', 'Sold'] as const)(
      'refuses a piece that is %s, naming the state it is in',
      async (state) => {
        const unsellable = ring({ state });
        const { flow, draft, reports, till } = counter({ 'YZK-00007': unsellable });

        await flow.add('YZK-00007', 'typed');

        expect(reports.refused).toHaveBeenCalledExactlyOnceWith(state, unsellable);
        expect(draft.items()).toEqual([]);
        expect(till.codeAnswered).not.toHaveBeenCalled();
      },
    );

    it('refuses a piece no drawer can be named for, on a till with none chosen', async () => {
      // An admin across two branches, neither of them the piece's.
      const { flow, draft, reports } = counter({ 'YZK-00007': ring() }, [
        AVCILAR_KASA,
        vault(21, 3, true),
      ]);
      expect(draft.vaultId()).toBeNull();

      await flow.add('YZK-00007', 'reader');

      expect(reports.refused).toHaveBeenCalledExactlyOnceWith('noDrawer', ring());
      expect(draft.items()).toEqual([]);
      expect(draft.vaultId()).toBeNull();
    });

    it('refuses a swept piece that is in another store than the drawer the till is on', async () => {
      const { flow, draft, reports } = counter({ 'YZK-00007': ring() }, [AVCILAR_KASA]);

      await flow.add('YZK-00007', 'reader');

      expect(reports.refused).toHaveBeenCalledExactlyOnceWith('wrongStore', ring());
      expect(draft.items()).toEqual([]);
      // The seller is standing at that counter: a refused piece moves nothing.
      expect(draft.vaultId()).toBe(AVCILAR_KASA.id);
    });

    it('says the first reason there is: on the fiş already, before the state it is in, before its drawer', async () => {
      const soldElsewhere = ring({ state: 'Sold', storeId: 2, storeName: 'Avcılar' });
      const first = counter({ 'YZK-00007': soldElsewhere });
      await first.draft.lockForPricing();
      first.draft.addItem(RING_LINE);

      await first.flow.add('YZK-00007', 'reader');

      expect(first.reports.refused).toHaveBeenCalledExactlyOnceWith('duplicate', soldElsewhere);

      const second = counter({ 'YZK-00007': soldElsewhere });

      await second.flow.add('YZK-00007', 'reader');

      expect(second.reports.refused).toHaveBeenCalledExactlyOnceWith('Sold', soldElsewhere);
    });

    it('asks no price of a piece it refuses, though nothing prices it either', async () => {
      const { flow, till, reports } = counter({
        'YZK-00007': ring({ state: 'Sold', price: null }),
      });

      await flow.add('YZK-00007', 'reader');

      expect(reports.refused).toHaveBeenCalledTimes(1);
      expect(till.askPrice).not.toHaveBeenCalled();
    });

    it('refuses a piece of another fiş kind, by the kind it is', async () => {
      // A silver bracelet on a gold fiş: refused at the tray, with the code left in the box.
      const bracelet = ring({
        id: 9,
        code: 'BLZ-00009',
        productName: 'Bileklik',
        metalType: 'Silver',
      });
      const { flow, draft, reports, till } = counter({ 'BLZ-00009': bracelet });
      await draft.lockForPricing();
      draft.addItem(RING_LINE);

      await flow.add('BLZ-00009', 'typed');

      expect(reports.wrongKind).toHaveBeenCalledExactlyOnceWith('Silver');
      expect(reports.refused).not.toHaveBeenCalled();
      expect(draft.items()).toEqual([RING_LINE]);
      expect(till.codeAnswered).not.toHaveBeenCalled();
    });
  });

  describe('what a piece settles once it is in', () => {
    it('clears the box of a code that was typed, and of no other', async () => {
      const typed = counter();
      const handed = counter();

      await typed.flow.add('YZK-00007', 'typed');
      await handed.flow.add('YZK-00007', 'handedOver');

      expect(typed.till.codeAnswered).toHaveBeenCalledTimes(1);
      expect(handed.till.codeAnswered).not.toHaveBeenCalled();
      expect(handed.draft.items()).toEqual([RING_LINE]);
    });

    it('takes the piece’s own store’s drawer on a till with none chosen', async () => {
      const { flow, draft } = counter({ 'YZK-00007': ring() }, [AVCILAR_KASA, KASA]);
      expect(draft.vaultId()).toBeNull();

      await flow.add('YZK-00007', 'reader');

      expect(draft.items()).toEqual([RING_LINE]);
      expect(draft.vaultId()).toBe(KASA.id);
    });

    it('moves an empty till to a handed-over piece’s store, where a swept one is refused', async () => {
      // Product detail's "satış ekranında devam et" names the piece, not the counter.
      const vaults = [AVCILAR_KASA, vault(17, 2), KASA];
      const handed = counter({ 'YZK-00007': ring() }, vaults);
      const swept = counter({ 'YZK-00007': ring() }, vaults);
      handed.draft.vaultId.set(AVCILAR_KASA.id);
      swept.draft.vaultId.set(AVCILAR_KASA.id);

      await handed.flow.add('YZK-00007', 'handedOver');
      await swept.flow.add('YZK-00007', 'reader');

      expect(handed.draft.items()).toEqual([RING_LINE]);
      expect(handed.draft.vaultId()).toBe(KASA.id);
      expect(swept.reports.refused).toHaveBeenCalledExactlyOnceWith('wrongStore', ring());
      expect(swept.draft.vaultId()).toBe(AVCILAR_KASA.id);
    });
  });

  describe('a piece nothing can price on the lock', () => {
    /** The feed was silent as the lock opened: the server answers no price for the piece at all. */
    const UNPRICED = ring({ price: null });

    it('asks the seller for its price, and puts nothing in at zero', async () => {
      const { flow, draft, priceAsked, said } = counter({ 'YZK-00007': UNPRICED }, [
        AVCILAR_KASA,
        KASA,
      ]);

      void flow.add('YZK-00007', 'typed');
      await settle();

      expect(priceAsked).toEqual([{ piece: RING_PIECE, drawerId: KASA.id, typed: true }]);
      expect(draft.items()).toEqual([]);
      // Not in yet: the drawer it named is written once it is.
      expect(draft.vaultId()).toBeNull();
      expect(said()).toBe(false);
    });

    it('asks the same of a piece whose answer leaves the price out altogether', async () => {
      // The field is optional on the wire: left out, it is no price, exactly as a null is.
      const { flow, draft, priceAsked } = counter({ 'YZK-00007': ring({ price: undefined }) });

      void flow.add('YZK-00007', 'reader');
      await settle();

      expect(priceAsked).toHaveLength(1);
      expect(draft.items()).toEqual([]);
    });

    it('takes a price of zero as the price it is: only no price is "no price"', async () => {
      // The server used to say "nothing prices this" as 0, and the till decoded it. It says so
      // itself now, so a zero is the card's own label — one that rounds to nothing — and is read
      // as any label is, not second-guessed into a question.
      const { flow, draft, priceAsked, said } = counter({ 'YZK-00007': ring({ price: 0 }) });

      await flow.add('YZK-00007', 'reader');

      expect(priceAsked).toEqual([]);
      expect(draft.items()).toEqual([{ ...RING_PIECE, price: 0, labelPrice: 0 }]);
      expect(said()).toBe(false);
    });

    it('is not over until that question has closed: the scanner’s queue waits behind it', async () => {
      const { flow, closeDialog } = counter({ 'YZK-00007': UNPRICED });

      const scan = scanning(flow.add('YZK-00007', 'reader'));
      await settle();
      expect(scan.settled).toBe(false);

      await closeDialog();

      expect(scan.settled).toBe(true);
    });

    it('lets the piece swept after it in only once the question has closed, and against the basket there is then', async () => {
      const next = ring({ id: 8, code: 'KLY-00008', productName: 'Kolye', price: 9_000 });
      const { flow, draft, priceAsked, closeDialog } = counter({
        'YZK-00007': UNPRICED,
        'KLY-00008': next,
      });

      void flow.add('YZK-00007', 'reader');
      void flow.add('KLY-00008', 'reader');
      await settle();

      // One question, and no line behind it.
      expect(priceAsked).toHaveLength(1);
      expect(draft.items()).toEqual([]);

      // Closed without a price: nothing of the first piece is added.
      await closeDialog();

      expect(draft.items().map((line) => line.productId)).toEqual([8]);
    });

    it('settles, a dialog later, what a priced piece settles as it lands', () => {
      const { flow, draft, till } = counter({}, [AVCILAR_KASA, KASA]);

      flow.landed({ drawerId: KASA.id, typed: true });

      expect(draft.vaultId()).toBe(KASA.id);
      expect(till.codeAnswered).toHaveBeenCalledTimes(1);
    });
  });

  describe('a lookup that failed', () => {
    it('marks the basket’s lock lapsed when the server no longer knows it, and says the rate needs renewing', async () => {
      const { flow, draft, reports, till } = counter({ 'KLY-00008': lockRefused() });
      await draft.lockForPricing();
      draft.addItem(RING_LINE);

      await flow.add('KLY-00008', 'typed');

      expect(draft.rateLock.expired()).toBe(true);
      expect(draft.rateStale()).toBe(true);
      expect(reports.renewFirst).toHaveBeenCalledTimes(1);
      // Not a failed scan: the code stays in the box.
      expect(reports.failed).not.toHaveBeenCalled();
      expect(reports.notFound).not.toHaveBeenCalled();
      expect(till.codeAnswered).not.toHaveBeenCalled();
    });

    it('says a code nothing answers to was not found', async () => {
      const { flow, draft, reports } = counter({});

      await flow.add('YOK-00000', 'typed');

      expect(reports.notFound).toHaveBeenCalledExactlyOnceWith('YOK-00000');
      expect(reports.failed).not.toHaveBeenCalled();
      expect(draft.items()).toEqual([]);
    });

    it.each([
      ['a 500', new HttpErrorResponse({ status: 500 })],
      ['a dropped connection', new HttpErrorResponse({ status: 0 })],
      ['anything else', new Error('unexpected')],
    ])('says %s as a scan that failed, never as a piece that is not there', async (_, failure) => {
      const { flow, draft, reports } = counter({ 'YZK-00007': failure });

      await flow.add('YZK-00007', 'reader');

      expect(reports.failed).toHaveBeenCalledExactlyOnceWith('YZK-00007');
      expect(reports.notFound).not.toHaveBeenCalled();
      expect(reports.renewFirst).not.toHaveBeenCalled();
      expect(draft.rateLock.expired()).toBe(false);
    });
  });

  describe('once the till has been left', () => {
    it('reads nothing when it was left while the lock was on its way', async () => {
      const { flow, reader, screen, said } = counter();

      const scan = scanning(flow.add('YZK-00007', 'reader'));
      screen.left = true;
      await settle();

      expect(reader.scan).not.toHaveBeenCalled();
      expect(scan.settled).toBe(false);
      expect(said()).toBe(false);
    });

    it('does nothing with a piece that answers afterwards', async () => {
      const { flow, draft, reader, till, screen, said } = counter();
      const lookup = heldLookup(reader);
      const scan = scanning(flow.add('YZK-00007', 'typed'));
      await settle();

      screen.left = true;
      lookup.answer(ring());
      await settle();

      expect(draft.items()).toEqual([]);
      expect(till.codeAnswered).not.toHaveBeenCalled();
      expect(scan.settled).toBe(false);
      expect(said()).toBe(false);
    });

    it('says nothing of a failure that lands afterwards, over whatever screen is open by then', async () => {
      const { flow, draft, reader, screen, said } = counter();
      const lookup = heldLookup(reader);
      void flow.add('YZK-00007', 'reader');
      await settle();

      screen.left = true;
      lookup.fail(lockRefused());
      await settle();

      expect(said()).toBe(false);
      expect(draft.rateLock.expired()).toBe(false);
    });
  });
});
