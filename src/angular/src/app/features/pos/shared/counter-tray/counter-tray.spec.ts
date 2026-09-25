import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { BoardPriceDto, GoldCoinDto, TenderKind } from '@core/api/models';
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
    (entered)="entries.push($event)"
    (dialogPicked)="dialogs.push($event)"
    (holdingChange)="holding = $event"
  />`,
})
class HostComponent {
  readonly buttons = signal([button('GoldCoin'), button('SilverBar'), button('CreditCard')]);
  readonly added: ValuableStock = { quantityOf: () => 0 };
  readonly admits = (kind: string) => kind !== 'SilverBar';
  readonly entries: PricedEntry[] = [];
  readonly dialogs: TenderKind[] = [];
  holding = false;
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

    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        {
          provide: ValuationsService,
          useValue: {
            getPriceBoard: () => {
              boardAsks++;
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

  it('asks the board again on opening only once its answer is older than a refresh', async () => {
    // Loaded with the counter. A tray opened a moment later prices from that answer.
    expect(boardAsks).toBe(1);
    await press('GoldCoin');
    expect(boardAsks).toBe(1);

    // Closed and opened again once that answer has aged past a refresh: asked again as it opens.
    await press('GoldCoin');
    const now = Date.now();
    const clock = vi.spyOn(Date, 'now').mockReturnValue(now + 60_000);

    await press('GoldCoin');
    expect(boardAsks).toBe(2);

    clock.mockRestore();
  });

  it('says when the prices could not be fetched, and fetches them again on request', async () => {
    // Every tap would otherwise open the price dialog with no word of why. The tray opens a minute
    // after the counter did, so it re-asks the board as it opens — and the feed has gone down since.
    boardAnswer = () => throwError(() => new Error('board down'));
    const clock = vi.spyOn(Date, 'now').mockReturnValue(Date.now() + 60_000);
    await press('GoldCoin');
    clock.mockRestore();
    expect(fixture.nativeElement.querySelector('app-load-error')).not.toBeNull();

    // Still said while the retry is on its way: a sentence that blinks out for every refresh, every
    // fifteen seconds, reads as the feed flapping.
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
  });
});
