import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { BoardPriceDto, GetPriceBoardParams, GoldCoinDto, TenderKind } from '@core/api/models';
import { ValuationsService } from '@core/api/valuations/valuations.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import type { KindButton } from '@shared/valuables/kind-buttons/kind-buttons';
import { GoldCoinCatalog, type ValuableStock } from '@shared/valuables/valuable';
import { providePrimeNG } from 'primeng/config';
import { type Observable, of, Subject, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import type { BoardLock } from '../price-board';
import { CounterTray, type PricedEntry } from './counter-tray';

const COINS: GoldCoinDto[] = [
  {
    id: 3,
    code: 'CEYREK_YENI',
    gramWeight: 1.75,
    fineness: 0.916,
    pureGoldGrams: 1.605,
    displayOrder: 1,
    isActive: true,
  },
];

const BOARD: BoardPriceDto[] = [
  {
    valuable: { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3, assetKey: 'COIN:3' },
    unitPrice: 10_900,
  },
];

/** What the board answers — swapped by a test to take the feed down. */
let boardAnswer: () => Observable<BoardPriceDto[]> = () => of(BOARD);

/** How many times the board has been asked. */
let boardAsks = 0;

/** What each ask carried, in order. */
let boardAsked: GetPriceBoardParams[] = [];

/** The open amount box's field, reached the way its template reaches it. */
function amountField(fixture: ComponentFixture<unknown>) {
  const quickAdd = fixture.debugElement.query(By.directive(ValuableQuickAdd))
    .componentInstance as unknown as { amountForm: FieldTree<{ amount: number | null }> };

  return quickAdd.amountForm.amount();
}

const button = (value: TenderKind): KindButton<TenderKind> => ({
  value,
  label: value,
  icon: 'pi-circle',
});

@Component({
  imports: [CounterTray],
  template: `<app-counter-tray
    [buttons]="buttons()"
    side="Buy"
    currency="TRY"
    [added]="added"
    idPrefix="test"
    [admits]="admits"
    [lock]="lock"
    [onScreen]="onScreen()"
    (entered)="entries.push($event)"
    (dialogPicked)="dialogs.push($event)"
    (holdingChange)="holding = $event"
    (opened)="opens = opens + 1"
  />`,
})
class HostComponent {
  readonly buttons = signal([button('GoldCoin'), button('SilverBar'), button('CreditCard')]);
  readonly added: ValuableStock = { quantityOf: () => 0 };
  readonly admits = (kind: string) => kind !== 'SilverBar';
  readonly entries: PricedEntry[] = [];
  readonly dialogs: TenderKind[] = [];
  holding = false;

  /** The basket's live rate lock: the board is asked on it, and not at all without one. */
  readonly lockId = signal<string | null>('lock-1');

  /** False while the phone is showing the other basket's tray in this one's place. */
  readonly onScreen = signal(true);
  readonly refused: string[] = [];
  opens = 0;

  /**
   * The basket's lock as the till hands it down — `SaleDraft.rateLock`, as much of it as a board
   * uses: the id it may be asked on, and where it says the server no longer knows one.
   */
  readonly lock: BoardLock = {
    liveId: this.lockId,
    refuse: (rateLockId) => void this.refused.push(rateLockId),
  };
}

describe('CounterTray', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const press = async (label: string): Promise<void> => {
    (
      fixture.nativeElement.querySelector(
        `app-kind-buttons button[aria-label="${label}"]`,
      ) as HTMLButtonElement
    ).click();
    await settle();
  };
  const tile = (key: string): HTMLButtonElement | null =>
    fixture.nativeElement.querySelector(`button[data-valuable="${key}"]`);
  const amountOf = () => amountField(fixture);

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    boardAnswer = () => of(BOARD);
    boardAsks = 0;
    boardAsked = [];

    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        {
          provide: ValuationsService,
          useValue: {
            getPriceBoard: (params: GetPriceBoardParams) => {
              boardAsks++;
              boardAsked.push(params);
              return boardAnswer();
            },
          },
        },
        {
          provide: GoldCoinCatalog,
          useValue: {
            coins: signal(COINS),
            selectableCoins: signal(COINS),
            byId: signal(new Map(COINS.map((coin) => [coin.id, coin]))),
          },
        },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    await settle();
  });

  it('opens a tray of tiles under the button, and closes it on a second press', async () => {
    expect(tile('GoldCoin:3')).toBeNull();

    await press('GoldCoin');
    expect(tile('GoldCoin:3')).not.toBeNull();

    await press('GoldCoin');
    expect(tile('GoldCoin:3')).toBeNull();
  });

  it('hands a tap back with the board price of one unit', async () => {
    await press('GoldCoin');

    tile('GoldCoin:3')!.click();
    await settle();

    expect(host.entries).toEqual([
      {
        entry: {
          ref: { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 },
          quantity: 1,
          replace: false,
        },
        price: 10_900,
      },
    ]);
  });

  it('hands a card back for its dialog instead of opening a tray', async () => {
    await press('CreditCard');

    expect(host.dialogs).toEqual(['CreditCard']);
    expect(fixture.nativeElement.querySelector('app-valuable-quick-add')).toBeNull();
  });

  it('does not open a tray the fiş cannot take', async () => {
    await press('SilverBar');

    expect(fixture.nativeElement.querySelector('app-valuable-quick-add')).toBeNull();
  });

  it('closes the tray when its button leaves the grid', async () => {
    await press('GoldCoin');

    // A watch went into the basket: the fiş is money-only now, and the metals leave the grid.
    host.buttons.set([button('CreditCard')]);
    await settle();

    expect(fixture.nativeElement.querySelector('app-valuable-quick-add')).toBeNull();
  });

  it('says while its box holds an amount not yet added, and stops when the tray closes', async () => {
    host.buttons.set([button('Cash'), button('CreditCard')]);
    await settle();
    await press('Cash');
    tile('Cash:TRY')!.click();
    await settle();

    amountOf().value.set(500);
    await settle();
    expect(host.holding).toBe(true);

    await press('Cash');
    expect(host.holding).toBe(false);
  });

  it('asks the board nothing until a tray is open, and once as one opens', async () => {
    // The basket holds a lock and the tray is shut: no tile is on screen, so no price is needed.
    // Both sides' boards used to be read on every lock the basket took, trays open or not.
    expect(boardAsks).toBe(0);

    await press('GoldCoin');

    expect(boardAsked).toEqual([{ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-1' }]);
  });

  it('asks nothing as a tray is closed and opened again on the same lock', async () => {
    // The answer on hand is that lock's, and on a lock it cannot change.
    await press('GoldCoin');
    await press('GoldCoin');
    await press('GoldCoin');
    expect(boardAsks).toBe(1);

    tile('GoldCoin:3')!.click();
    await settle();
    expect(host.entries.at(-1)?.price).toBe(10_900);
  });

  it('asks nothing however long a tray stays open', async () => {
    // A board used to be asked again every fifteen seconds for as long as its tray was open. On a
    // lock the answer cannot change, and a clock asks the server nothing.
    vi.useFakeTimers();

    // Not `settle`: `whenStable` waits on timers, and these only move when the test moves them.
    const pass = async (ms: number): Promise<void> => {
      fixture.detectChanges();
      await vi.advanceTimersByTimeAsync(ms);
      fixture.detectChanges();
    };

    try {
      (
        fixture.nativeElement.querySelector(
          'app-kind-buttons button[aria-label="GoldCoin"]',
        ) as HTMLButtonElement
      ).click();
      await pass(0);
      expect(boardAsks).toBe(1);

      await pass(60_000);

      expect(boardAsks).toBe(1);
      tile('GoldCoin:3')!.click();
      await pass(0);
      expect(host.entries.at(-1)?.price).toBe(10_900);
    } finally {
      vi.useRealTimers();
    }
  });

  it('asks nothing for another kind picked, a tile tapped or an amount typed in the open tray', async () => {
    host.buttons.set([button('GoldCoin'), button('Cash'), button('CreditCard')]);
    await settle();
    await press('GoldCoin');
    tile('GoldCoin:3')!.click();
    await settle();

    // The one answer prices every kind.
    await press('Cash');
    tile('Cash:TRY')!.click();
    await settle();
    amountOf().value.set(500);
    await settle();

    expect(boardAsks).toBe(1);
  });

  it('asks nothing for a lock the basket takes while the tray is shut, and once when a tray opens on it', async () => {
    // A piece scanned, then another basket: each took a lock, and neither showed a tile.
    host.lockId.set('lock-2');
    await settle();
    host.lockId.set('lock-3');
    await settle();
    expect(boardAsks).toBe(0);

    await press('GoldCoin');

    expect(boardAsked).toEqual([{ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-3' }]);
  });

  it('prices no tap on a lock the basket left while the tray was shut', async () => {
    // Answered on lock-1 and kept while the tray is shut — but only for as long as lock-1 is the
    // basket's. Reopened on lock-2, the tiles carry nothing until lock-2's own answer lands.
    await press('GoldCoin');
    await press('GoldCoin');
    host.lockId.set('lock-2');
    await settle();
    expect(boardAsks).toBe(1);

    const onNewLock = new Subject<BoardPriceDto[]>();
    boardAnswer = () => onNewLock;
    (
      fixture.nativeElement.querySelector(
        'app-kind-buttons button[aria-label="GoldCoin"]',
      ) as HTMLButtonElement
    ).click();
    // Not `settle`: the ask on lock-2 is pending, and `whenStable` would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    expect(boardAsked.at(-1)?.RateLockId).toBe('lock-2');
    tile('GoldCoin:3')!.click();
    fixture.detectChanges();
    expect(host.entries.at(-1)?.price).toBeNull();

    onNewLock.next([{ ...BOARD[0], unitPrice: 11_050 }]);
    onNewLock.complete();
    await settle();

    tile('GoldCoin:3')!.click();
    await settle();
    expect(host.entries.at(-1)?.price).toBe(11_050);
  });

  it('asks nothing while the phone is showing the other basket in its place', async () => {
    // A tray left open and then switched away from is not on screen. On a lock taken meanwhile it
    // is asked when the seller switches back to it — once — and not before.
    await press('GoldCoin');
    host.onScreen.set(false);
    await settle();
    host.lockId.set('lock-2');
    await settle();
    expect(boardAsks).toBe(1);

    host.onScreen.set(true);
    await settle();

    expect(boardAsks).toBe(2);
    expect(boardAsked.at(-1)).toEqual({ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-2' });
  });

  it('says when the prices could not be fetched, and fetches them again on request', async () => {
    // Every tap would otherwise open the price dialog with no word of why.
    boardAnswer = () => throwError(() => new Error('board down'));
    await press('GoldCoin');
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();

    // Still said while the retry is on its way: a sentence that blinked out for the length of it
    // would read as the feed having come back.
    const answer = new Subject<BoardPriceDto[]>();
    boardAnswer = () => answer;
    (fixture.nativeElement.querySelector('app-load-error button') as HTMLButtonElement).click();
    // Not `settle`: the pending ask is a pending task, and `whenStable` would wait on it for good.
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();

    answer.next(BOARD);
    answer.complete();
    await settle();
    expect(fixture.nativeElement.querySelector('app-load-error')).toBeNull();

    tile('GoldCoin:3')!.click();
    await settle();
    expect(host.entries.at(-1)?.price).toBe(10_900);

    // Answered now, and no longer a failure to come back to: shut and opened again, it asks nothing.
    await press('GoldCoin');
    await press('GoldCoin');
    expect(boardAsks).toBe(2);
  });

  it('asks again for a board whose ask failed when its tray is next opened', async () => {
    // No clock retries it. The seller coming back to the tray is the next reason to ask.
    boardAnswer = () => throwError(() => new Error('board down'));
    await press('GoldCoin');
    expect(boardAsks).toBe(1);
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();

    boardAnswer = () => of(BOARD);
    await press('GoldCoin');
    expect(boardAsks).toBe(1);

    await press('GoldCoin');

    expect(boardAsks).toBe(2);
    expect(fixture.nativeElement.querySelector('app-load-error')).toBeNull();
    tile('GoldCoin:3')!.click();
    await settle();
    expect(host.entries.at(-1)?.price).toBe(10_900);
  });

  it('does not say a failure on one lock over the first read on the next, the tray shut in between', async () => {
    // The verdict is about the ask that failed. Lock-1's board failed; the tray was shut, and the
    // basket is on lock-2 by the time it opens again. Nothing has failed on lock-2.
    boardAnswer = () => throwError(() => new Error('board down'));
    await press('GoldCoin');
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();
    await press('GoldCoin');

    const onNewLock = new Subject<BoardPriceDto[]>();
    boardAnswer = () => onNewLock;
    host.lockId.set('lock-2');
    await settle();
    (
      fixture.nativeElement.querySelector(
        'app-kind-buttons button[aria-label="GoldCoin"]',
      ) as HTMLButtonElement
    ).click();
    // Not `settle`: the ask on lock-2 is pending, and `whenStable` would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    expect(boardAsked.at(-1)?.RateLockId).toBe('lock-2');
    expect(fixture.nativeElement.querySelector('app-load-error')).toBeNull();

    onNewLock.next(BOARD);
    onNewLock.complete();
    await settle();
    expect(fixture.nativeElement.querySelector('app-load-error')).toBeNull();
  });

  it('does not say it under the open tray either, once the basket is on another lock', async () => {
    boardAnswer = () => throwError(() => new Error('board down'));
    await press('GoldCoin');
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();

    const onNewLock = new Subject<BoardPriceDto[]>();
    boardAnswer = () => onNewLock;
    host.lockId.set('lock-2');
    fixture.detectChanges();
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('app-load-error')).toBeNull();

    onNewLock.error(new Error('board down'));
    await settle();
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();
  });

  it('says when a tray opens — and not again as it moves to another kind', async () => {
    host.buttons.set([button('GoldCoin'), button('Cash')]);
    await settle();

    await press('GoldCoin');
    expect(host.opens).toBe(1);

    // The board on screen prices every kind: moving between them shows no price that was not
    // already there, so it is not a new pricing.
    await press('Cash');
    expect(host.opens).toBe(1);

    await press('Cash');
    await press('Cash');
    expect(host.opens).toBe(2);
  });

  it('asks the board on the basket’s lock, and again when the basket takes a new one under an open tray', async () => {
    await press('GoldCoin');
    expect(boardAsked.at(-1)).toEqual({ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-1' });

    host.lockId.set('lock-2');
    await settle();

    expect(boardAsks).toBe(2);
    expect(boardAsked.at(-1)).toEqual({ Side: 'Buy', QuoteIn: 'TRY', RateLockId: 'lock-2' });
  });

  it('asks nothing and prices no tap while the basket has no live lock', async () => {
    // Lapsed, or a new one still on its way. A price read now could enter a basket that is sealed
    // on another snapshot.
    host.lockId.set(null);
    await settle();
    await press('GoldCoin');

    tile('GoldCoin:3')!.click();
    await settle();

    expect(boardAsks).toBe(0);
    expect(host.entries.at(-1)?.price).toBeNull();
  });

  it('reports a lock the server no longer knows', async () => {
    await press('GoldCoin');
    boardAnswer = () =>
      throwError(() => new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }));

    host.lockId.set('lock-2');
    await settle();

    expect(host.refused).toEqual(['lock-2']);
  });

  it('prices no tap on the lock the basket has left while the new one’s board is on its way', async () => {
    // The tiles were priced on lock-1. The basket is on lock-2 now and its board has not answered:
    // a tap must not carry lock-1's figure into a basket that will be sealed on lock-2.
    await press('GoldCoin');
    const onNewLock = new Subject<BoardPriceDto[]>();
    boardAnswer = () => onNewLock;

    host.lockId.set('lock-2');
    // Not `settle`: the ask on lock-2 is pending, and `whenStable` would wait on it for good.
    fixture.detectChanges();
    fixture.detectChanges();

    tile('GoldCoin:3')!.click();
    fixture.detectChanges();
    expect(host.entries.at(-1)?.price).toBeNull();

    onNewLock.next([{ ...BOARD[0], unitPrice: 11_050 }]);
    onNewLock.complete();
    await settle();

    tile('GoldCoin:3')!.click();
    await settle();
    expect(host.entries.at(-1)?.price).toBe(11_050);
  });
});
