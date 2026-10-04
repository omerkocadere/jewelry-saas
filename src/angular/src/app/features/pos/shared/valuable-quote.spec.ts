import { HttpErrorResponse } from '@angular/common/http';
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
import type { ValuableRef } from '@shared/valuables/valuable';
import { type Observable, of, Subject, throwError } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { injectValuableQuote, QUOTE_REFRESH_MS, valuableQuery } from './valuable-quote';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const scrap22: ValuableRef = { kind: 'ScrapGold', currency: null, purity: '22K', goldCoinId: null };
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
      Kind: 'ScrapGold',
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

/**
 * The figure the quote writes into a price field nobody has typed in answers one question — this
 * valuable, on this lock — and goes when the question does. A line saved from the dialog carries
 * whatever is in that field, so a figure left behind by a lock the basket has since left would put a
 * price from one snapshot into a basket sealed on another.
 */
describe('injectValuableQuote — an untouched price is the answer to the question on screen', () => {
  /** What each ask is answered with — swapped by a test. */
  let answer: (query: ValueValuableParams) => Observable<ValuationDto>;

  /** Every question put to the server, in order. */
  let asked: ValueValuableParams[];

  const priced = (unitPrice: number): ValuationDto => ({
    unitPrice,
    amount: unitPrice,
    pureGoldGrams: 1.605,
    rateUsed: 7_000,
  });

  beforeEach(() => {
    vi.useFakeTimers();
    asked = [];
    answer = () => of(priced(11_250));

    TestBed.configureTestingModule({
      providers: [
        {
          provide: ValuationsService,
          useValue: {
            valueValuable: (query: ValueValuableParams) => {
              asked.push(query);
              return answer(query);
            },
          },
        },
      ],
    });
  });

  afterEach(() => vi.useRealTimers());

  async function settle(): Promise<void> {
    TestBed.tick();
    await vi.advanceTimersByTimeAsync(0);
    TestBed.tick();
  }

  /** A new line's dialog, open on a çeyrek and wired the way `ItemDialog` wires it. */
  async function open() {
    const lockId = signal<string | null>('lock-1');
    const goldCoinId = signal<number | null>(3);
    const price = signal<number | null>(null);
    const dirty = signal(false);
    const refused: string[] = [];

    const quote = TestBed.runInInjectionContext(() =>
      injectValuableQuote(
        {
          visible: signal(true),
          kind: signal<ValuableKind>('GoldCoin'),
          currency: signal<SettlementUnit>('TRY'),
          purity: signal<Karat>('22K'),
          goldCoinId,
          side: 'Sell',
          quoteIn: signal<DisplayCurrency>('TRY'),
          rateLockId: lockId,
          lockRefused: (id) => refused.push(id),
        },
        { value: price, dirty, set: (next) => price.set(next) },
      ),
    );
    await settle();

    return { lockId, goldCoinId, price, dirty, refused, quote };
  }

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

  it('keeps the figure when the same question is asked again and the ask fails', async () => {
    // The fifteen-second refresh over a dropped connection. The lock has not changed, so the figure
    // already in the field is still that lock's — emptying it would take a good price off the form.
    const line = await open();
    answer = () => throwError(() => new Error('the connection dropped'));

    await vi.advanceTimersByTimeAsync(QUOTE_REFRESH_MS);
    await settle();

    expect(asked).toHaveLength(2);
    expect(line.price()).toBe(11_250);
  });

  it('reports a lock the server no longer knows', async () => {
    answer = () =>
      throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }));

    const line = await open();

    expect(line.refused).toEqual(['lock-1']);
  });
});
