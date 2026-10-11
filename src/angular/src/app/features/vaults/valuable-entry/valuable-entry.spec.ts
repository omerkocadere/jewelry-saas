import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { GoldCoinDto } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import {
  GoldCoinCatalog,
  isSameValuable,
  type ValuableRef,
  type ValuableStock,
} from '@shared/valuables/valuable';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import type { ValuableLine } from '../valuable-lines/valuable-lines';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { ValuableQuickAdd } from '@shared/valuables/valuable-quick-add/valuable-quick-add';
import { ValuableEntryPanel } from './valuable-entry';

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

/** The open amount box's field, reached the way its template reaches it. */
function amountField(fixture: ComponentFixture<unknown>) {
  const quickAdd = fixture.debugElement.query(By.directive(ValuableQuickAdd))
    .componentInstance as unknown as { amountForm: FieldTree<{ amount: number | null }> };

  return quickAdd.amountForm.amount();
}

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };

@Component({
  imports: [ValuableEntryPanel],
  template: `<app-valuable-entry
    [(lines)]="lines"
    [stock]="stock()"
    idPrefix="test"
    (holdingChange)="holding = $event"
  />`,
})
class HostComponent {
  readonly lines = signal<readonly ValuableLine[]>([]);
  readonly stock = signal<ValuableStock | null>(null);
  holding = false;
}

describe('ValuableEntryPanel', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const kindButton = (label: string): HTMLButtonElement =>
    fixture.nativeElement.querySelector(`app-kind-buttons button[aria-label="${label}"]`);
  const tile = (key: string): HTMLButtonElement =>
    fixture.nativeElement.querySelector(`button[data-valuable="${key}"]`);
  const tiles = (): string[] =>
    Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>(
        'button[data-valuable]',
      ),
      (button) => button.dataset['valuable']!,
    );
  const amountOf = () => amountField(fixture);

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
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

  it('adds a line per valuable as its tiles are tapped', async () => {
    kindButton('valuable.kind.GoldCoin').click();
    await settle();

    tile('GoldCoin:3').click();
    tile('GoldCoin:3').click();
    await settle();

    expect(host.lines().map((line) => [line.ref, line.quantity])).toEqual([[ceyrek, 2]]);
  });

  it('greys a kind the drawer holds none of, when the entry takes something out', async () => {
    host.stock.set({ quantityOf: (ref) => (isSameValuable(ref, ceyrek) ? 1 : 0) });
    await settle();

    expect(kindButton('valuable.kind.GoldCoin').disabled).toBe(false);
    expect(kindButton('valuable.gramGold').disabled).toBe(true);
    expect(kindButton('valuable.scrap').disabled).toBe(true);
  });

  it('keeps gold on two buttons, so a drawer of hurda alone greys gram altın and nothing else', async () => {
    host.stock.set({ quantityOf: (ref) => (ref.kind === 'Gold' && ref.purity === '22K' ? 30 : 0) });
    await settle();

    expect(kindButton('valuable.scrap').disabled).toBe(false);
    expect(kindButton('valuable.gramGold').disabled).toBe(true);
  });

  it('offers hurda every karat below gram altın, and gram altın the one', async () => {
    kindButton('valuable.scrap').click();
    await settle();

    expect(tiles()).toEqual([
      'Gold:8K',
      'Gold:10K',
      'Gold:14K',
      'Gold:18K',
      'Gold:21K',
      'Gold:22K',
    ]);

    kindButton('valuable.gramGold').click();
    await settle();

    expect(tiles()).toEqual(['Gold:24K']);
  });

  it('never offers 24 ayar as unbarcoded jewellery', async () => {
    kindButton('valuable.kind.GoldJewelry').click();
    await settle();

    expect(tiles()).not.toContain('GoldJewelry:24K');
    expect(tiles()).toContain('GoldJewelry:22K');
  });

  it('stops a tile once the list has taken all the drawer holds', async () => {
    host.stock.set({ quantityOf: (ref) => (isSameValuable(ref, ceyrek) ? 1 : 0) });
    await settle();
    kindButton('valuable.kind.GoldCoin').click();
    await settle();

    tile('GoldCoin:3').click();
    await settle();

    expect(tile('GoldCoin:3').disabled).toBe(true);
    expect(host.lines()[0].quantity).toBe(1);
  });

  it('reopens a weighed line in its box from the pencil, on the line it holds', async () => {
    kindButton('valuable.scrap').click();
    await settle();
    tile('Gold:22K').click();
    await settle();
    amountOf().value.set(50);
    await settle();
    fixture.nativeElement.querySelector('button[data-add]').click();
    await settle();

    // Another kind is open by now, so the pencil has to bring the line's own tray back.
    kindButton('valuable.kind.GoldCoin').click();
    await settle();
    fixture.nativeElement
      .querySelector('app-valuable-line-list button .pi-pencil')
      .closest('button')
      .click();
    await settle();

    expect(amountOf().value()).toBe(50);
    expect(kindButton('valuable.scrap').getAttribute('aria-pressed')).toBe('true');
  });

  it('tells the dialog while an amount waits in the box', async () => {
    kindButton('valuable.scrap').click();
    await settle();
    tile('Gold:22K').click();
    await settle();

    amountOf().value.set(50);
    await settle();

    expect(host.holding).toBe(true);
  });

  /** The dialog greys "kaydet" on `holdingChange`; this is the sentence that says why. */
  it('says why the save waits while an amount sits in the box, and not after it is added', async () => {
    const pending = () => (fixture.nativeElement as HTMLElement).textContent ?? '';

    kindButton('valuable.scrap').click();
    await settle();
    tile('Gold:22K').click();
    await settle();
    expect(pending()).not.toContain('valuable.palette.pending');

    amountOf().value.set(50);
    await settle();
    expect(pending()).toContain('valuable.palette.pending');

    fixture.nativeElement.querySelector('button[data-add]').click();
    await settle();
    expect(pending()).not.toContain('valuable.palette.pending');
  });
});
