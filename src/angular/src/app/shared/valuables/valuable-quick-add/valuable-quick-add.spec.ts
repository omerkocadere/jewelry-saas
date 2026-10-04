import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import type { GoldCoinDto, ValuableKind } from '@core/api/models';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { beforeEach, describe, expect, it } from 'vitest';
import {
  GoldCoinCatalog,
  isSameValuable,
  type ValuableEntry,
  type ValuableRef,
  type ValuableStock,
} from '../valuable';
import { ValuableQuickAdd } from './valuable-quick-add';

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
  {
    id: 7,
    code: 'YARIM_YENI',
    gramWeight: 3.5,
    fineness: 0.916,
    pureGoldGrams: 3.21,
    displayOrder: 2,
    isActive: true,
  },
];

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const bar22: ValuableRef = { kind: 'GoldBar', currency: null, purity: '22K', goldCoinId: null };
const lira: ValuableRef = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null };

function holding(...rows: [ValuableRef, number][]): ValuableStock {
  return { quantityOf: (ref) => rows.find(([held]) => isSameValuable(held, ref))?.[1] ?? 0 };
}

@Component({
  imports: [ValuableQuickAdd],
  template: `<app-valuable-quick-add
    [kind]="kind()"
    [stock]="stock()"
    [added]="added()"
    [replaces]="replaces()"
    currency="TRY"
    [suggestedAmount]="suggested()"
    (entered)="entries.push($event)"
    (holdingChange)="holding = $event"
  />`,
})
class HostComponent {
  readonly kind = signal<ValuableKind>('GoldCoin');
  readonly stock = signal<ValuableStock | null>(null);
  readonly added = signal<ValuableStock>(holding());
  readonly replaces = signal<ValuableStock | null>(null);
  readonly suggested = signal<number | null>(null);
  readonly entries: ValuableEntry[] = [];
  holding = false;
}

/** The amount box, reached the way its template reaches it. */
interface QuickAddSeams {
  amountForm: FieldTree<{ amount: number | null }>;
}

describe('ValuableQuickAdd', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const tile = (key: string): HTMLButtonElement =>
    fixture.nativeElement.querySelector(`button[data-valuable="${key}"]`);
  const amountBox = (): HTMLElement | null => fixture.nativeElement.querySelector('[data-amount]');
  const seams = (): QuickAddSeams =>
    fixture.debugElement.query(By.directive(ValuableQuickAdd)).componentInstance as QuickAddSeams;

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  /** Presses "Ekle" as a seller would: after the figure they typed is on screen. */
  async function confirm(): Promise<void> {
    await settle();
    (fixture.nativeElement.querySelector('button[data-add]') as HTMLButtonElement).click();
    await settle();
  }

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The two sentences read back here: which bound a refused amount is told.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
        }),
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

    // A message is translated as it is drawn, so its sentence has to be loaded before the tray is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    await settle();
  });

  it('adds one coin per tap, with no box in between', async () => {
    tile('GoldCoin:3').click();
    tile('GoldCoin:3').click();
    await settle();

    expect(host.entries).toEqual([
      { ref: ceyrek, quantity: 1, replace: false },
      { ref: ceyrek, quantity: 1, replace: false },
    ]);
    expect(amountBox()).toBeNull();
  });

  it('asks the weight of a gram line, then sets the line to it', async () => {
    host.kind.set('GoldBar');
    await settle();

    tile('GoldBar:22K').click();
    await settle();
    expect(amountBox()).not.toBeNull();

    seams().amountForm.amount().value.set(5);
    await confirm();

    expect(host.entries).toEqual([{ ref: bar22, quantity: 5, replace: true }]);
    expect(amountBox()).toBeNull();
  });

  it('refuses a weight the drawer cannot give', async () => {
    host.kind.set('GoldBar');
    host.stock.set(holding([bar22, 20]));
    await settle();

    tile('GoldBar:22K').click();
    await settle();
    seams().amountForm.amount().value.set(25);
    await confirm();

    expect(host.entries).toEqual([]);
    expect(amountBox()).not.toBeNull();
  });

  it('lets a line already on the list be set up to its own weight plus what is left', async () => {
    // Stock is what the drawer can still give once the list is counted, so the line's own 5 g is
    // not "taken" from it — correcting 5 g to 25 g needs only 20 more.
    host.kind.set('GoldBar');
    host.stock.set(holding([bar22, 20]));
    host.added.set(holding([bar22, 5]));
    await settle();

    tile('GoldBar:22K').click();
    await settle();

    expect(seams().amountForm.amount().value()).toBe(5);

    seams().amountForm.amount().value.set(25);
    await confirm();

    expect(host.entries).toEqual([{ ref: bar22, quantity: 25, replace: true }]);
  });

  it('opens money at par on what is still owed', async () => {
    host.kind.set('Cash');
    host.suggested.set(1_500);
    await settle();

    tile('Cash:TRY').click();
    await settle();

    expect(seams().amountForm.amount().value()).toBe(1_500);

    await confirm();

    expect(host.entries).toEqual([{ ref: lira, quantity: 1_500, replace: true }]);
  });

  it('opens money at par already on the list on the figure that closes the fiş', async () => {
    // ₺1.000 in lira is on the fiş and ₺500 is still owed: the box offers ₺1.500 for the line, so
    // "Güncelle" settles it — opening on the ₺1.000 alone left the seller to do the sum.
    host.kind.set('Cash');
    host.added.set(holding([lira, 1_000]));
    host.suggested.set(500);
    await settle();

    tile('Cash:TRY').click();
    await settle();
    expect(seams().amountForm.amount().value()).toBe(1_500);

    await confirm();
    expect(host.entries).toEqual([{ ref: lira, quantity: 1_500, replace: true }]);
  });

  it('opens money at par on the line alone once nothing is owed', async () => {
    host.kind.set('Cash');
    host.added.set(holding([lira, 1_000]));
    await settle();

    tile('Cash:TRY').click();
    await settle();

    expect(seams().amountForm.amount().value()).toBe(1_000);
  });

  it('opens on the line with its figure selected, so the first key replaces it', async () => {
    // With the caret parked after "43,00 gr", Backspace hit the suffix and did nothing at all.
    host.kind.set('GoldBar');
    host.added.set(holding([bar22, 43]));
    await settle();

    tile('GoldBar:22K').click();
    await settle();

    const input = document.getElementById('quickAddAmount') as HTMLInputElement;
    expect(document.activeElement).toBe(input);
    expect(input.value).not.toBe('');
    expect([input.selectionStart, input.selectionEnd]).toEqual([0, input.value.length]);
  });

  it('says nothing of an empty box left for another tile, and offers no Ekle until it has a figure', async () => {
    // Leaving 22K empty for 24K flashed "22K Gram Altın alanı zorunludur" — an empty box is nothing
    // to add, not a mistake.
    host.kind.set('GoldBar');
    await settle();
    tile('GoldBar:22K').click();
    await settle();

    seams().amountForm.amount().markAsTouched();
    await settle();
    expect(amountBox()!.querySelector('app-field-error')!.textContent!.trim()).toBe('');
    expect(
      (fixture.nativeElement.querySelector('button[data-add]') as HTMLButtonElement).disabled,
    ).toBe(true);

    seams().amountForm.amount().value.set(5);
    await settle();
    expect(
      (fixture.nativeElement.querySelector('button[data-add]') as HTMLButtonElement).disabled,
    ).toBe(false);
  });

  it('closes the box when the tray moves to another kind', async () => {
    host.kind.set('GoldBar');
    await settle();
    tile('GoldBar:22K').click();
    await settle();

    host.kind.set('GoldCoin');
    await settle();

    expect(amountBox()).toBeNull();
  });

  it('measures the box against the line it replaces, not every row of the valuable', async () => {
    // 12,30 g already on a lot row; a typed weight opens a new row. The box starts empty, says "Ekle",
    // and may take only what the drawer still has — not that plus the lot's grams.
    host.kind.set('GoldBar');
    host.stock.set(holding([bar22, 20]));
    host.added.set(holding([bar22, 12.3]));
    host.replaces.set(holding());
    await settle();

    tile('GoldBar:22K').click();
    await settle();

    expect(seams().amountForm.amount().value()).toBeNull();
    expect(fixture.nativeElement.querySelector('button[data-add]').textContent).toContain(
      'common.add',
    );

    seams().amountForm.amount().value.set(25);
    await confirm();
    expect(host.entries).toEqual([]);

    seams().amountForm.amount().value.set(20);
    await confirm();
    expect(host.entries).toEqual([{ ref: bar22, quantity: 20, replace: true }]);
  });

  it('keeps the figure it opened on when the open tile is tapped again', async () => {
    host.kind.set('Cash');
    host.suggested.set(1_500);
    await settle();

    tile('Cash:TRY').click();
    await settle();
    tile('Cash:TRY').click();
    await settle();

    expect(seams().amountForm.amount().value()).toBe(1_500);
  });

  it('says while an amount is typed but not yet added', async () => {
    // A screen must not send, or seal a fiş, with a figure still sitting in the box.
    host.kind.set('GoldBar');
    await settle();
    tile('GoldBar:22K').click();
    await settle();
    expect(host.holding).toBe(false);

    seams().amountForm.amount().value.set(5);
    await settle();
    expect(host.holding).toBe(true);

    await confirm();
    expect(host.holding).toBe(false);
  });

  /**
   * The amount typed through the box PrimeNG draws, not written to the field. A bound handed to
   * that box is a clamp: as focus leaves it, and on Enter, a figure outside the bound becomes the
   * bound and the form is told the bound. On the tray that was a typed 0 added as a line of 0,01 —
   * a hundredth of a gram, or a kuruş, that nobody typed — and an amount with a digit too many
   * added as the most a line may be.
   */
  describe('an amount typed in the box itself', () => {
    /** The amount box as PrimeNG drew it. */
    const amountInput = () => document.getElementById('quickAddAmount') as HTMLInputElement;

    /** What the tray says under its box. */
    const message = () => amountBox()?.querySelector('app-field-error')?.textContent?.trim() ?? '';

    /** The 22K tile's box, open and empty, ready to be typed in. */
    async function open22K() {
      host.kind.set('GoldBar');
      await settle();
      tile('GoldBar:22K').click();
      await settle();

      return numberBox(amountInput());
    }

    /**
     * The two ways an entry ends on the tray: the tap on "Ekle" takes the focus from the box, or
     * Enter — which the tray's own template turns into the same confirm.
     */
    const ENDINGS = [
      [
        'the tap on "Ekle"',
        async (box: ReturnType<typeof numberBox>) => {
          box.leave();
          await confirm();
        },
      ],
      [
        'Enter in the box',
        async (box: ReturnType<typeof numberBox>) => {
          box.enter();
          await settle();
        },
      ],
    ] as const;

    it.each(ENDINGS)('adds nothing for a weight of nothing, on %s', async (_, end) => {
      const box = await open22K();

      box.type('0');
      await end(box);

      expect(host.entries).toEqual([]);
      // Still open, on what the seller typed: the box has not turned it into the least it takes.
      expect(amountBox()).not.toBeNull();
      expect(seams().amountForm.amount().value()).toBe(0);
      expect(amountInput().value).toMatch(/^0\.00\b/);
      expect(message()).toContain('>= 0.01');
    });

    it('adds no line for a weight of nothing when another tile is tapped over it', async () => {
      const box = await open22K();

      box.type('0');
      box.leave();
      await settle();
      tile('GoldBar:24K').click();
      await settle();

      // The box is the 24K tile's now, and empty: the 0 went nowhere.
      expect(host.entries).toEqual([]);
      expect(seams().amountForm.amount().value()).toBeNull();
      expect(amountInput().value).toBe('');
    });

    it('adds the weight typed, as typed', async () => {
      const box = await open22K();

      box.type('5.25');
      box.leave();
      await confirm();

      expect(host.entries).toEqual([{ ref: bar22, quantity: 5.25, replace: true }]);
      expect(amountBox()).toBeNull();
    });

    it('still keeps a minus sign out of the box', async () => {
      // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it.
      const box = await open22K();

      box.type('-5');

      expect(seams().amountForm.amount().value()).toBe(5);
    });

    it.each(ENDINGS)(
      'adds nothing for an amount over the most a line may be, on %s',
      async (_, end) => {
        // Lira into the drawer, with nothing capping it but the server's own ceiling. Clamped,
        // 99.999.999 went onto the fiş as ₺9.999.999,99.
        host.kind.set('Cash');
        await settle();
        tile('Cash:TRY').click();
        await settle();
        const box = numberBox(amountInput());

        box.type('99999999');
        await end(box);

        expect(host.entries).toEqual([]);
        expect(amountBox()).not.toBeNull();
        expect(seams().amountForm.amount().value()).toBe(99_999_999);
        expect(amountInput().value).toBe('₺99,999,999.00');
        expect(message()).toContain('<= 9,999,999.99');
      },
    );
  });
});
