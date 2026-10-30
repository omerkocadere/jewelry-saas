import { type HttpContext, HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type {
  DisplayCurrency,
  Karat,
  SettlementUnit,
  ValuableKind,
  ValuationDto,
  ValueValuableParams,
} from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import type { ValuableRef } from '@shared/valuables/valuable';
import { type Observable, of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { isAtLabel, type LineLock } from './sale-draft';
import { injectValuableQuote, valuableQuery } from './valuable-quote';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const scrap22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };
const dollar: ValuableRef = { kind: 'Cash', currency: 'USD', purity: null, goldCoinId: null };

/**
 * The question asked of `GET /api/Valuations` for one unit of a valuable. One function, because the
 * line dialogs ask it while a line is being built and a rate renewal asks it again for every line
 * in the basket — and the two have to get the same answer for the same valuable.
 */
describe('valuableQuery', () => {
  it('names a coin by its id and nothing else', () => {
    expect(valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1')).toEqual({
      Kind: 'GoldCoin',
      GoldCoinId: 3,
      Quantity: 1,
      Side: 'Sell',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('names weighed metal by its karat, in the numeric form the query binder reads', () => {
    // "22", not "22K": query binding goes through `Enum.TryParse` — see `Karat.cs`.
    expect(valuableQuery(scrap22, 'Buy', 'TRY', 'lock-1')).toEqual({
      Kind: 'Gold',
      Purity: '22',
      Quantity: 1,
      Side: 'Buy',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('names a banknote by its currency, priced in the fiş’s own', () => {
    expect(valuableQuery(dollar, 'Buy', 'TRY', 'lock-1')).toEqual({
      Kind: 'Cash',
      Currency: 'USD',
      Quantity: 1,
      Side: 'Buy',
      QuoteIn: 'TRY',
      RateLockId: 'lock-1',
    });
  });

  it('carries the lock it is asked on', () => {
    expect(valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-2').RateLockId).toBe('lock-2');
  });
});

/** What each ask is answered with — swapped by a test. */
let answer: (query: ValueValuableParams) => Observable<ValuationDto>;

/** Every question put to the server, in order. */
let asked: ValueValuableParams[];

/** The request options each ask went out with, in order. */
let askedWith: ({ context?: HttpContext } | undefined)[];

const priced = (unitPrice: number): ValuationDto => ({
  unitPrice,
  amount: unitPrice,
  pureGoldGrams: 1.605,
  rateUsed: 7_000,
});

/** Fake timers and a stubbed valuation endpoint, for each describe below that opens a quote. */
function withStubbedValuations(): void {
  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    askedWith = [];
    answer = () => of(priced(11_250));

    TestBed.configureTestingModule({
      providers: [
        {
          provide: ValuationsService,
          useValue: {
            valueValuable: (query: ValueValuableParams, options?: { context?: HttpContext }) => {
              asked.push(query);
              askedWith.push(options);
              return answer(query);
            },
          },
        },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());
}

async function settle(): Promise<void> {
  TestBed.tick();
  await vi.advanceTimersByTimeAsync(0);
  TestBed.tick();
}

/**
 * A new line's dialog, wired the way `ItemDialog` wires it: open on a çeyrek, on a live lock, unless
 * `start` says otherwise.
 */
async function open(
  start: Partial<{
    lockId: string | null;
    lockOpening: boolean;
    lockExpired: boolean;
    goldCoinId: number | null;
    visible: boolean;
    kind: ValuableKind;
  }> = {},
) {
  const on = {
    lockId: 'lock-1' as string | null,
    lockOpening: false,
    lockExpired: false,
    goldCoinId: 3 as number | null,
    visible: true,
    kind: 'GoldCoin' as ValuableKind,
    ...start,
  };

  const visible = signal(on.visible);
  const currency = signal<SettlementUnit>('TRY');
  const lockId = signal(on.lockId);
  const lockOpening = signal(on.lockOpening);
  const lockExpired = signal(on.lockExpired);
  const goldCoinId = signal(on.goldCoinId);
  const price = signal<number | null>(null);
  const dirty = signal(false);
  const refused: string[] = [];
  let lockAsks = 0;

  const quote = TestBed.runInInjectionContext(() =>
    injectValuableQuote(
      {
        visible,
        kind: signal(on.kind),
        currency,
        purity: signal<Karat>('22K'),
        goldCoinId,
        side: 'Sell',
        quoteIn: signal<DisplayCurrency>('TRY'),
        lock: signal<LineLock>({
          id: lockId,
          opening: lockOpening,
          expired: lockExpired,
          need: () => void lockAsks++,
          refuse: (id) => void refused.push(id),
        }),
      },
      { value: price, dirty, set: (next) => price.set(next) },
    ),
  );
  await settle();

  return {
    visible,
    currency,
    lockId,
    lockOpening,
    lockExpired,
    goldCoinId,
    price,
    dirty,
    refused,
    /** How many times the quote has asked the till for a lock. */
    lockAsks: () => lockAsks,
    quote,
  };
}

/**
 * The figure the quote writes into a price field nobody has typed in answers one question — this
 * valuable, on this lock — and goes when the question does. A line saved from the dialog carries
 * whatever is in that field, so a figure left behind by a lock the basket has since left would put a
 * price from one snapshot into a basket sealed on another.
 */
describe('injectValuableQuote — an untouched price is the answer to the question on screen', () => {
  withStubbedValuations();

  it('asks on the basket’s lock and fills the field with the answer', async () => {
    const line = await open();

    expect(asked).toEqual([valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1')]);
    expect(line.price()).toBe(11_250);
  });

  it('empties the field, and asks nothing, once the basket has no live lock', async () => {
    // Lapsed while the dialog sat open. "Satırı ekle" now would save the old lock's figure with no
    // label beside it — a line a renewal would never move.
    const line = await open();

    line.lockId.set(null);
    await settle();

    expect(line.price()).toBeNull();
    expect(line.quote.standardUnitPrice()).toBeNull();
    expect(asked).toHaveLength(1);
  });

  it('shows no figure from the lock the basket has left while the new one’s answer is on its way', async () => {
    const line = await open();
    const onNewLock = new Subject<ValuationDto>();
    answer = () => onNewLock;

    line.lockId.set('lock-2');
    await settle();

    expect(asked.at(-1)?.RateLockId).toBe('lock-2');
    expect(line.price()).toBeNull();

    onNewLock.next(priced(11_300));
    onNewLock.complete();
    await settle();

    expect(line.price()).toBe(11_300);
  });

  it('empties the field while another valuable’s price is on its way', async () => {
    // The same rule from the other side of the question: a yarım must not be saved at the çeyrek's
    // price in the moment before its own lands.
    const line = await open();
    const onYarim = new Subject<ValuationDto>();
    answer = () => onYarim;

    line.goldCoinId.set(4);
    await settle();

    expect(line.price()).toBeNull();

    onYarim.next(priced(22_500));
    onYarim.complete();
    await settle();

    expect(line.price()).toBe(22_500);
  });

  it('leaves a price the seller typed where it is, whatever the lock does', async () => {
    const line = await open();
    line.price.set(11_000);
    line.dirty.set(true);

    line.lockId.set(null);
    await settle();
    expect(line.price()).toBe(11_000);

    line.lockId.set('lock-2');
    await settle();
    expect(line.price()).toBe(11_000);
  });

  it('fills a field that was only held back, once nothing holds it', async () => {
    // "Toplam" pressed over an empty quantity: there is nothing to convert, nobody typed, and the
    // dialog counts the box as argued for as long as it means the whole line — a unit price must not
    // be written into it. The çeyrek's figure stays through a change to a yarım.
    const line = await open();
    line.dirty.set(true);
    answer = () => of(priced(22_500));

    line.goldCoinId.set(4);
    await settle();
    expect(line.price()).toBe(11_250);

    // Back to "Birim fiyat". The box is nobody's again, and what it holds is the price of a coin
    // this line is no longer for.
    line.dirty.set(false);
    await settle();

    expect(line.price()).toBe(22_500);
  });

  it('asks its price once, however long the dialog stays open', async () => {
    // A quote used to be asked again every fifteen seconds. On a lock every answer to one question
    // is the same figure, and a clock asks the server nothing.
    const line = await open();

    await vi.advanceTimersByTimeAsync(60_000);
    await settle();

    expect(asked).toHaveLength(1);
    expect(line.price()).toBe(11_250);
  });

  it('asks nothing when the dialog is opened again on the same valuable on the same lock', async () => {
    // The answer it has is that lock's, and on a lock it cannot have changed.
    const line = await open();

    line.visible.set(false);
    await settle();
    line.visible.set(true);
    await settle();

    expect(asked).toHaveLength(1);
    expect(line.price()).toBe(11_250);
    expect(line.quote.rate()).toBe(7_000);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it('asks nothing for a valuable this lock has already priced, picked a second time', async () => {
    const line = await open();
    answer = () => of(priced(22_500));
    line.goldCoinId.set(4);
    await settle();
    expect(asked).toHaveLength(2);

    line.goldCoinId.set(3);
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.price()).toBe(11_250);

    line.goldCoinId.set(4);
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.price()).toBe(22_500);
  });

  it('keeps "nothing quotes this" as that lock’s answer too', async () => {
    answer = () => of({ unitPrice: null, amount: null, pureGoldGrams: 0, rateUsed: null });
    const line = await open();

    line.visible.set(false);
    await settle();
    line.visible.set(true);
    await settle();

    expect(asked).toHaveLength(1);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.failed()).toBe(false);
    expect(line.quote.rate()).toBeNull();
  });

  it('asks again once the basket is on another lock, and shows none of the old lock’s figure meanwhile', async () => {
    const line = await open();
    const onNewLock = new Subject<ValuationDto>();
    answer = () => onNewLock;

    line.lockId.set('lock-2');
    await settle();

    expect(asked.map((query) => query.RateLockId)).toEqual(['lock-1', 'lock-2']);
    expect(line.price()).toBeNull();
    expect(line.quote.isQuoting()).toBe(true);
  });

  it('shows nothing another lock answered for a valuable this lock has not priced itself', async () => {
    // Lock-1 priced a çeyrek and a yarım. On lock-2 only the çeyrek has been asked: the yarım's
    // figure is lock-1's, and must not be the one that fills the field.
    const line = await open();
    answer = () => of(priced(22_500));
    line.goldCoinId.set(4);
    await settle();
    line.goldCoinId.set(3);
    await settle();

    answer = () => of(priced(11_300));
    line.lockId.set('lock-2');
    await settle();
    expect(line.price()).toBe(11_300);

    const onNewLock = new Subject<ValuationDto>();
    answer = () => onNewLock;
    line.goldCoinId.set(4);
    await settle();

    expect(asked.at(-1)).toEqual({
      ...valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-2'),
      GoldCoinId: 4,
    });
    expect(line.price()).toBeNull();
    expect(line.quote.isQuoting()).toBe(true);
  });

  it('asks again for a price whose ask failed when the dialog is next opened', async () => {
    // No answer is no figure, and nothing retries it on a clock: the seller types a price, or
    // comes back for one.
    answer = () => throwError(() => new Error('the connection dropped'));
    const line = await open();
    expect(asked).toHaveLength(1);
    expect(line.price()).toBeNull();

    answer = () => of(priced(11_250));
    line.visible.set(false);
    await settle();
    expect(asked).toHaveLength(1);

    line.visible.set(true);
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.price()).toBe(11_250);
  });

  it('asks again for a price whose ask failed when the question next changes', async () => {
    answer = () => throwError(() => new Error('the connection dropped'));
    const line = await open();
    answer = () => of(priced(22_500));

    line.goldCoinId.set(4);
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.price()).toBe(22_500);
  });

  it('reports a lock the server no longer knows', async () => {
    answer = () =>
      throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }));

    const line = await open();

    expect(line.refused).toEqual(['lock-1']);
  });
});

/**
 * A dialog opened before its lock has landed is waiting for a price, not out of one. On an empty
 * basket that is every valuable dialog — opening it is what takes the lock — and "Kur yok — fiyatı
 * elle girin" there was an instruction: a seller who obeyed it had typed in the field, and the
 * lock's own price never filled it.
 */
describe('injectValuableQuote — a lock on its way is a wait, not an outage', () => {
  withStubbedValuations();

  it('reads as quoting, with nothing asked yet, while the basket’s lock is on its way', async () => {
    const line = await open({ lockId: null, lockOpening: true });

    expect(asked).toEqual([]);
    expect(line.quote.isQuoting()).toBe(true);
  });

  it('goes on reading as quoting from the lock landing to its answer', async () => {
    // One wait to the seller, with no "no rate" between its two halves.
    const onLock = new Subject<ValuationDto>();
    answer = () => onLock;
    const line = await open({ lockId: null, lockOpening: true });

    line.lockOpening.set(false);
    line.lockId.set('lock-1');
    await settle();

    expect(asked).toHaveLength(1);
    expect(line.quote.isQuoting()).toBe(true);

    onLock.next(priced(11_250));
    onLock.complete();
    await settle();

    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.rate()).toBe(7_000);
    expect(line.price()).toBe(11_250);
  });

  it.each([
    ['the dialog is closed', { visible: false }],
    ['no coin has been picked', { goldCoinId: null }],
    ['the money is the fiş’s own', { kind: 'Cash' as const }],
  ])('is not quoting for a lock on its way while %s — nothing would be asked', async (_, start) => {
    const line = await open({ lockId: null, lockOpening: true, ...start });

    expect(line.quote.isQuoting()).toBe(false);
  });

  it('is not a wait, and not a lapse, when the lock would not open', async () => {
    // The open failed, and the interceptor has said so. Nothing is coming and no lock has run
    // out: what this is said as is the next block's.
    const line = await open({ lockId: null, lockOpening: false });

    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.isLapsed()).toBe(false);
    expect(line.quote.rate()).toBeNull();
  });
});

/**
 * The commoner way a dropped connection meets a first line. A quote is never sent without a lock,
 * so what fails is the lock — and that used to read "Kur yok — fiyatı elle girin", the sentence
 * kept for a server that answered that nothing quotes the valuable. Obeying it saves a line with no
 * label. It is said as what it is, a price that could not be read, and its retry asks for the lock.
 */
describe('injectValuableQuote — a lock that would not open is a price that could not be read', () => {
  withStubbedValuations();

  /** A dialog on a çeyrek whose lock was asked for and would not open. */
  const withoutALock = () => open({ lockId: null });

  it('says the price could not be read, with no question ever sent', async () => {
    const line = await withoutALock();

    expect(line.quote.failed()).toBe(true);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.isLapsed()).toBe(false);
    expect(asked).toEqual([]);
  });

  it('asks for the lock again when the seller retries — once, and asks no price', async () => {
    const line = await withoutALock();
    expect(line.lockAsks()).toBe(1);

    line.quote.retry();
    await settle();

    expect(line.lockAsks()).toBe(2);
    expect(asked).toEqual([]);
  });

  it('reads as fetching while the retried lock is on its way, and asks its price as that lands', async () => {
    const line = await withoutALock();
    line.quote.retry();

    // The till opens one.
    line.lockOpening.set(true);
    await settle();

    expect(line.quote.failed()).toBe(false);
    expect(line.quote.isQuoting()).toBe(true);

    line.lockOpening.set(false);
    line.lockId.set('lock-1');
    await settle();

    expect(asked).toEqual([valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1')]);
    expect(line.lockAsks()).toBe(2);
    expect(line.quote.failed()).toBe(false);
    expect(line.price()).toBe(11_250);
    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it('says so again when the retried lock will not open either, and asks nothing by itself', async () => {
    const line = await withoutALock();
    line.quote.retry();

    line.lockOpening.set(true);
    await settle();
    line.lockOpening.set(false);
    await settle();

    expect(line.quote.failed()).toBe(true);
    expect(line.lockAsks()).toBe(2);
  });

  it('leaves a price the seller typed where it is, through the failure, the retry and the answer', async () => {
    const line = await withoutALock();
    line.price.set(11_000);
    line.dirty.set(true);
    await settle();

    line.quote.retry();
    line.lockOpening.set(true);
    await settle();
    line.lockOpening.set(false);
    line.lockId.set('lock-1');
    await settle();

    expect(line.price()).toBe(11_000);
    // Saved as argued, against the label the lock brought.
    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it.each([
    ['the dialog is closed', { visible: false }],
    ['no coin has been picked', { goldCoinId: null }],
    ['the money is the fiş’s own', { kind: 'Cash' as const }],
  ])('is not said while %s — no price is wanted', async (_, start) => {
    const line = await open({ lockId: null, ...start });

    expect(line.quote.failed()).toBe(false);
  });

  it('is a wait while a lock is on its way and a lapse once one has run out, and never a failure then', async () => {
    const waiting = await open({ lockId: null, lockOpening: true });
    expect(waiting.quote.failed()).toBe(false);

    const lapsed = await open({ lockId: null, lockExpired: true });
    expect(lapsed.quote.failed()).toBe(false);
    expect(lapsed.quote.isLapsed()).toBe(true);
  });

  it('is told apart from nothing quoting the valuable, which only a server that answered can say', async () => {
    answer = () => of({ unitPrice: null, amount: null, pureGoldGrams: 0, rateUsed: null });
    const line = await open();

    expect(asked).toHaveLength(1);
    expect(line.quote.failed()).toBe(false);
    expect(line.quote.rate()).toBeNull();
  });
});

/**
 * A request that failed is not "nobody quotes this". "Kur yok — fiyatı elle girin" is an instruction,
 * and a seller who obeys it saves a line with no label, which a renewal never moves. The refresh that
 * used to heal a dropped connection in fifteen seconds is gone, so the failure is a state of its own,
 * with a retry that is a tap.
 */
describe('injectValuableQuote — a request that failed is its own state, with a way out', () => {
  withStubbedValuations();

  const dropped = () => throwError(() => new Error('the connection dropped'));

  it('says the ask failed, and not that nothing quotes this', async () => {
    answer = dropped;
    const line = await open();

    expect(line.quote.failed()).toBe(true);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.isLapsed()).toBe(false);
    expect(line.quote.rate()).toBeNull();
  });

  it('is not a failure when the server answers that nothing quotes this', async () => {
    // The feed's silence: the request went through, and its answer is "no price". That one is the
    // seller's to type.
    answer = () => of({ unitPrice: null, amount: null, pureGoldGrams: 0, rateUsed: null });
    const line = await open();

    expect(line.quote.failed()).toBe(false);
  });

  it('claims its own failure, so the interceptor does not toast what the dialog shows', async () => {
    await open();

    expect(askedWith[0]?.context?.get(SUPPRESS_ERRORS)).toBe('all');
  });

  it('asks once more on the same lock when the seller retries, and goes on saying so meanwhile', async () => {
    answer = dropped;
    const line = await open();
    const retried = new Subject<ValuationDto>();
    answer = () => retried;

    line.quote.retry();
    await settle();

    expect(asked).toEqual([
      valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1'),
      valuableQuery(ceyrek, 'Sell', 'TRY', 'lock-1'),
    ]);
    // The lock is there: it is the price that is asked again, and no lock.
    expect(line.lockAsks()).toBe(0);
    // A sentence that went away for the length of the retry would read as the price having come.
    expect(line.quote.failed()).toBe(true);
    expect(line.quote.isQuoting()).toBe(false);

    retried.next(priced(11_250));
    retried.complete();
    await settle();

    expect(line.quote.failed()).toBe(false);
    expect(line.quote.rate()).toBe(7_000);
    expect(line.price()).toBe(11_250);
    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it('stays a failure when the retry fails too', async () => {
    answer = dropped;
    const line = await open();

    line.quote.retry();
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.quote.failed()).toBe(true);
  });

  it('leaves a price the seller typed where it is, through the failure, the retry and the answer', async () => {
    answer = dropped;
    const line = await open();
    line.price.set(11_000);
    line.dirty.set(true);
    await settle();

    answer = () => of(priced(11_250));
    line.quote.retry();
    await settle();

    expect(line.quote.failed()).toBe(false);
    expect(line.price()).toBe(11_000);
    // And it is saved as argued, against the label the retry brought.
    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it('does not carry the failure over to another question', async () => {
    // The çeyrek's ask failed. A yarım picked next has not failed: its own ask is out.
    answer = dropped;
    const line = await open();
    const onYarim = new Subject<ValuationDto>();
    answer = () => onYarim;

    line.goldCoinId.set(4);
    await settle();

    expect(line.quote.failed()).toBe(false);
    expect(line.quote.isQuoting()).toBe(true);
  });

  it('is a lapse, not a failure, when the server no longer knows the lock', async () => {
    answer = () =>
      throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }));
    const line = await open();

    // What the till does with the refusal: the holder lapses, and hands that down.
    expect(line.refused).toEqual(['lock-1']);
    line.lockId.set(null);
    line.lockExpired.set(true);
    await settle();

    expect(line.quote.failed()).toBe(false);
    expect(line.quote.isLapsed()).toBe(true);
  });
});

/**
 * A dialog takes the basket's lock only when what it shows needs a price. One that opens on the
 * fiş's own money takes none — so when the seller turns it to dollars, the quote itself has to ask
 * for the lock. Left waiting on one nobody asked for, its price would never come.
 */
describe('injectValuableQuote — a price wanted with no lock to ask it on asks for the lock', () => {
  withStubbedValuations();

  it('asks for nothing while the money is the fiş’s own', async () => {
    const line = await open({ kind: 'Cash', lockId: null });

    expect(line.lockAsks()).toBe(0);
    expect(asked).toEqual([]);
  });

  it('asks for the lock as the selection turns to money that has a rate, then asks its one price', async () => {
    const line = await open({ kind: 'Cash', lockId: null });

    line.currency.set('USD');
    await settle();

    expect(line.lockAsks()).toBe(1);
    expect(asked).toEqual([]);

    // The till opens one: on its way — a wait, said as one — and then here.
    line.lockOpening.set(true);
    await settle();
    expect(line.quote.isQuoting()).toBe(true);

    line.lockOpening.set(false);
    line.lockId.set('lock-1');
    await settle();

    expect(line.lockAsks()).toBe(1);
    expect(asked).toEqual([valuableQuery(dollar, 'Sell', 'TRY', 'lock-1')]);
    expect(line.price()).toBe(11_250);
  });

  it('asks for none while the basket holds a live one, whatever the selection turns to', async () => {
    const line = await open({ kind: 'Cash' });

    line.currency.set('USD');
    await settle();

    expect(line.lockAsks()).toBe(0);
    expect(asked).toEqual([valuableQuery(dollar, 'Sell', 'TRY', 'lock-1')]);
  });

  it('asks for none while one is already on its way', async () => {
    // How a dialog that quotes opens on an empty basket: the till asked for the lock as it opened.
    const line = await open({ lockId: null, lockOpening: true });

    expect(line.lockAsks()).toBe(0);
  });

  it('asks over a lock that has run out too — whether another may be taken is the basket’s to say', async () => {
    // An empty basket takes a new one; a basket with lines says "Kur eskidi" and takes none. The
    // quote knows neither, and a dialog turned to dollars over an empty basket's lapsed lock would
    // otherwise read "Kur eskidi" with nothing in it to press.
    const line = await open({ lockId: null, lockExpired: true });

    expect(line.lockAsks()).toBe(1);
  });

  it('does not ask again by itself when the lock would not open', async () => {
    // The open failed and the interceptor has said so. Asking again because the lock's own state
    // moved would be a request loop against a server that is already refusing.
    const line = await open({ lockId: null });
    expect(line.lockAsks()).toBe(1);

    line.lockOpening.set(true);
    await settle();
    line.lockOpening.set(false);
    await settle();

    expect(line.lockAsks()).toBe(1);
    expect(line.quote.isQuoting()).toBe(false);
  });

  it('asks again when the question next changes, and when the dialog is next opened', async () => {
    const line = await open({ lockId: null });

    line.goldCoinId.set(4);
    await settle();
    expect(line.lockAsks()).toBe(2);

    line.visible.set(false);
    await settle();
    expect(line.lockAsks()).toBe(2);

    line.visible.set(true);
    await settle();
    expect(line.lockAsks()).toBe(3);
  });
});

/**
 * A dialog still open when the lock it is priced on runs out is not out of a rate: the one it had
 * has lapsed. "Kur yok — fiyatı elle girin" there told the seller to type a price for a reason that
 * was not true — that sentence is the feed's silence, and stays its.
 *
 * <p>Read off the lock itself, not off the basket: an empty basket is never "stale", and a dialog
 * left open on one through the lapse was told there was no rate.</p>
 */
describe('injectValuableQuote — a lapsed lock is said as lapsed, not as an outage', () => {
  withStubbedValuations();

  it('reads as lapsed once the lock has run out, whatever the basket holds', async () => {
    const line = await open();

    // As the holder hands it down, on an empty basket as much as a full one: the lock is no longer
    // live, and it has lapsed.
    line.lockId.set(null);
    line.lockExpired.set(true);
    await settle();

    expect(line.quote.isLapsed()).toBe(true);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.rate()).toBeNull();
    expect(asked).toHaveLength(1);
  });

  it('reads as quoting, not as lapsed, while a new lock is on its way over the one that ran out', async () => {
    // The holder keeps a lapsed lock until its replacement is here. A dialog opened on an empty
    // basket that still holds one takes a new lock as it opens: that is the same wait as any other
    // open, and "Kur eskidi" for its length would be a warning about something already being fixed.
    const line = await open({ lockId: null, lockOpening: true, lockExpired: true });

    expect(line.quote.isQuoting()).toBe(true);
    expect(line.quote.isLapsed()).toBe(false);
  });

  it('is an outage, not a lapse, when nothing quotes on a live lock', async () => {
    // A lock opened in the feed's silence is silent too: the lock is good, and the price is the
    // seller's to type.
    answer = () => of({ unitPrice: null, amount: null, pureGoldGrams: 0, rateUsed: null });
    const line = await open();

    expect(asked).toHaveLength(1);
    expect(line.quote.isLapsed()).toBe(false);
    expect(line.quote.isQuoting()).toBe(false);
    expect(line.quote.rate()).toBeNull();
  });
});

/**
 * The label a line leaves its dialog with — the tenant's own price for one unit of it, on the basket's
 * lock. A rate renewal moves a line that still stands at its label and leaves an argued one alone,
 * so a label lost to the timing of a request turns a price nobody argued into one a renewal will
 * never touch.
 */
describe('injectValuableQuote — the label a line is saved with', () => {
  withStubbedValuations();

  /** The çeyrek row the dialog was opened to correct, carrying the label it was added at. */
  const edited = { valuable: ceyrek, labelPrice: 11_250 };

  const neverAnswers = () => new Subject<ValuationDto>();

  it('is the answer on screen', async () => {
    const line = await open();

    expect(line.quote.labelOnSave(null)).toBe(11_250);
  });

  it('keeps an edited row’s own label when it is saved before its quote lands', async () => {
    // Opened to change a quantity and saved at once. The price was never argued.
    answer = neverAnswers;
    const line = await open();

    expect(line.quote.labelOnSave(edited)).toBe(11_250);
  });

  it('keeps an edited row’s own label when the lock lapses with the dialog open', async () => {
    const line = await open();

    line.lockId.set(null);
    await settle();

    expect(line.quote.labelOnSave(edited)).toBe(11_250);
  });

  it('drops an edited row’s label once its valuable is changed and nothing has answered', async () => {
    // A çeyrek's label is not a yarım's.
    const line = await open();
    answer = neverAnswers;

    line.goldCoinId.set(4);
    await settle();

    expect(line.quote.labelOnSave(edited)).toBeNull();
  });

  it('gives a changed valuable the label of its own answer', async () => {
    const line = await open();
    answer = () => of(priced(22_500));

    line.goldCoinId.set(4);
    await settle();

    expect(line.quote.labelOnSave(edited)).toBe(22_500);
  });

  it('saves a typed price as argued, with the label of the answer on screen', async () => {
    const line = await open();
    line.price.set(11_000);
    line.dirty.set(true);
    await settle();

    const labelPrice = line.quote.labelOnSave(null);

    expect(line.price()).toBe(11_000);
    expect(labelPrice).toBe(11_250);
    expect(isAtLabel({ basis: 'PerUnit', price: 11_000, labelPrice })).toBe(false);
  });

  it('has none for a new line nothing has answered', async () => {
    answer = neverAnswers;
    const line = await open();

    expect(line.quote.labelOnSave(null)).toBeNull();
  });

  it('has none for money in the fiş’s own currency, whose price is its face', async () => {
    const line = await open({ kind: 'Cash' });

    expect(line.quote.labelOnSave(null)).toBeNull();
  });
});
