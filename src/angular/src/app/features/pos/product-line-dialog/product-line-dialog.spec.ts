import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { LookupData } from '@core/data/lookup-data';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { DraftItem, ScannedPiece } from '../shared/sale-draft';
import { ProductLineDialog } from './product-line-dialog';

@Component({
  imports: [ProductLineDialog],
  template: `
    <app-product-line-dialog
      [(visible)]="open"
      [editing]="editing()"
      [unpriced]="unpriced()"
      currency="TRY"
      (saved)="saved.push($event)"
    />
  `,
})
class HostComponent {
  readonly open = signal(true);
  readonly editing = signal<DraftItem | null>(null);
  readonly unpriced = signal<ScannedPiece | null>(null);
  readonly saved: DraftItem[] = [];
}

/** The ring as the scanner hands it over: everything a line holds but its money. */
const RING: ScannedPiece = {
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

/** The same ring as a row already in the basket, at `price` against `labelPrice`. */
const row = (price: number, labelPrice: number | null): DraftItem => ({
  ...RING,
  price,
  labelPrice,
});

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  priceForm: FieldTree<{ price: number | null }>;
  floor(): number | null;
  labelPrice(): number | null;
}

/**
 * The one-field dialog a barcoded piece's price is typed in — and, since a piece nothing can price
 * no longer goes into the basket at ₺0,00, the place the seller prices such a piece for the first
 * time.
 */
describe('ProductLineDialog', () => {
  const isAnyAdmin = signal(false);
  /** How far under the label a seller may go, in percent. */
  const latitude = signal(0);

  beforeEach(() => {
    isAnyAdmin.set(false);
    latitude.set(0);

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        // The sentences read back here: which bound a refused figure is told, and that an empty
        // box is asked for.
        provideTranslocoTesting({
          'validation.min': '{{field}} >= {{min}}',
          'validation.max': '{{field}} <= {{max}}',
          'validation.required': '{{field}} is required',
        }),
        { provide: SessionStore, useValue: { isAnyAdmin } },
        {
          provide: LookupData,
          useValue: { tenantSettings: () => ({ sellerLatitudePercent: latitude() }) },
        },
      ],
    });
  });

  /** The dialog, open on whatever `arrange` put in front of it. */
  async function open(arrange: (host: HostComponent) => void) {
    // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
    await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

    const fixture = TestBed.createComponent(HostComponent);
    const host = fixture.componentInstance;
    arrange(host);
    fixture.detectChanges();
    await fixture.whenStable();

    const dialog = fixture.debugElement.query(By.directive(ProductLineDialog))
      .componentInstance as unknown as DialogSeams;

    return {
      host,
      dialog,
      /**
       * Writes `price` to the field and submits the form, round the box. What is typed through the
       * box is under "a figure typed in the box itself".
       */
      save: async (price: number) => {
        dialog.priceForm.price().value.set(price);
        await submit(dialog.priceForm);
        fixture.detectChanges();
        await fixture.whenStable();
      },
      /** Lets a press reach the form, and the form's answer reach the screen. */
      settle: async () => {
        fixture.detectChanges();
        await fixture.whenStable();
        fixture.detectChanges();
      },
      /** One pass of the screen and nothing awaited: what the next line does, it does at once. */
      pass: () => fixture.detectChanges(),
    };
  }

  describe('pricing a scanned piece nothing could price', () => {
    const unpriced = (host: HostComponent) => host.unpriced.set(RING);

    it('opens on an empty box, with no label to go back to and no floor to read', async () => {
      // Nothing is suggested: the server had no figure, and a made-up one would be sold by a tap.
      const { dialog } = await open(unpriced);

      expect(dialog.priceForm.price().value()).toBeNull();
      expect(dialog.labelPrice()).toBeNull();
      expect(dialog.floor()).toBeNull();
    });

    it('adds the piece at the price the seller typed, with no label', async () => {
      const { host, save } = await open(unpriced);

      await save(21_000);

      expect(host.saved).toEqual([{ ...RING, price: 21_000, labelPrice: null }]);
      expect(host.open()).toBe(false);
    });

    it('does not take a price of nothing for it', async () => {
      // The line this dialog was opened to prevent: ₺0,00, completable, with no floor on the server.
      const { host, dialog, save } = await open(unpriced);

      await save(0);

      expect(host.saved).toEqual([]);
      expect(host.open()).toBe(true);
      expect(
        dialog.priceForm
          .price()
          .errors()
          .map((error) => error.kind),
      ).toContain('min');
    });

    it('does not take it for an owner either, who has no floor', async () => {
      isAnyAdmin.set(true);
      const { host, save } = await open(unpriced);

      await save(0);

      expect(host.saved).toEqual([]);
    });

    it('adds nothing when the box is left empty', async () => {
      const { host, dialog } = await open(unpriced);

      await submit(dialog.priceForm);

      expect(host.saved).toEqual([]);
      expect(host.open()).toBe(true);
    });
  });

  /**
   * The same rules, through the box PrimeNG draws. A bound handed to that box is a clamp: as focus
   * leaves it, and on Enter, a figure outside the bound becomes the bound and the form is told the
   * bound — so the figure was saved, at a price nobody typed, and the bound's message could not be
   * reached by typing. Every case above writes the field directly and never met it.
   */
  describe('a figure typed in the box itself', () => {
    /** The price box as PrimeNG drew it. */
    const priceInput = () => document.querySelector<HTMLInputElement>('#productLinePrice')!;

    /** The dialog's own button, as its footer drew it — outside the form, tied to it by `form=`. */
    const saveButton = () =>
      document.querySelector<HTMLButtonElement>('button[form="productLineForm"]')!;

    const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

    /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
    const ENDINGS = [
      ['the tap on the button', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    it.each(ENDINGS)(
      'refuses a price of nothing for a piece with no label, on %s',
      async (_, ending) => {
        const { host, dialog, settle } = await open((h) => h.unpriced.set(RING));
        const box = numberBox(priceInput());

        box.type('0');
        box[ending]();
        saveButton().click();
        await settle();

        expect(host.saved).toEqual([]);
        expect(host.open()).toBe(true);
        // Still what the seller typed: the box has not turned it into the least it would take.
        expect(dialog.priceForm.price().value()).toBe(0);
        expect(priceInput().value).toBe('₺0.00');
        expect(dialogText()).toContain('sale.unitPrice >= 0.01');
      },
    );

    it.each(ENDINGS)('refuses a figure under the seller’s floor, on %s', async (_, ending) => {
      // Ten percent under a label of 21.233,14: the floor is 19.109,82. Clamped, 15.000 became a
      // line at the floor — a price the seller never typed, saved by the same tap.
      latitude.set(10);
      const { host, dialog, settle } = await open((h) => h.editing.set(row(21_233.14, 21_233.14)));
      expect(dialog.floor()).toBe(19_109.82);
      const box = numberBox(priceInput());

      box.type('15000');
      box[ending]();
      saveButton().click();
      await settle();

      expect(host.saved).toEqual([]);
      expect(host.open()).toBe(true);
      expect(dialog.priceForm.price().value()).toBe(15_000);
      expect(priceInput().value).toBe('₺15,000.00');
      // The bound as this locale writes a number — the figure the line under the box reads.
      expect(dialogText()).toContain('sale.unitPrice >= 19,109.82');
    });

    it('saves a figure typed at the floor, as typed', async () => {
      latitude.set(10);
      const { host, settle } = await open((h) => h.editing.set(row(21_233.14, 21_233.14)));
      const box = numberBox(priceInput());

      box.type('19109.82');
      box.leave();
      saveButton().click();
      await settle();

      expect(host.saved).toEqual([row(19_109.82, 21_233.14)]);
      expect(host.open()).toBe(false);
    });

    it('still keeps a minus sign out of the box', async () => {
      // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it.
      const { dialog } = await open((h) => h.unpriced.set(RING));

      numberBox(priceInput()).type('-5');

      expect(dialog.priceForm.price().value()).toBe(5);
    });

    it.each(ENDINGS)('refuses a price over the most a line may be, on %s', async (_, ending) => {
      // One digit too many on a piece priced by hand. Clamped, 99.999.999 became a line at
      // 9.999.999,99 — the most the server takes, and a price nobody typed.
      const { host, dialog, settle } = await open((h) => h.unpriced.set(RING));
      const box = numberBox(priceInput());

      box.type('99999999');
      box[ending]();
      saveButton().click();
      await settle();

      expect(host.saved).toEqual([]);
      expect(host.open()).toBe(true);
      expect(dialog.priceForm.price().value()).toBe(99_999_999);
      expect(priceInput().value).toBe('₺99,999,999.00');
      expect(dialogText()).toContain('sale.unitPrice <= 9,999,999.99');
    });

    it('shows a figure far longer than any price as it was typed, and refuses it', async () => {
      // Nothing stops the keys: the box is told no ceiling, so a finger left on a digit fills it.
      // It reads what was typed, and the form says why it will not do.
      const { host, settle } = await open((h) => h.unpriced.set(RING));
      const box = numberBox(priceInput());

      box.type('123456789012345');
      box.leave();
      saveButton().click();
      await settle();

      expect(host.saved).toEqual([]);
      expect(priceInput().value).toBe('₺123,456,789,012,345.00');
      expect(dialogText()).toContain('sale.unitPrice <= 9,999,999.99');
    });
  });

  /**
   * One dialog serves every piece, and the till can close it on one and open it on the next in two
   * passes running: a scan waiting behind the dialog asks its own price the moment this one closes.
   * The panel has not finished leaving by then, and never does — so what clears the form may not
   * wait for it to.
   */
  describe('an opening that follows a closing at once', () => {
    const priceInput = () => document.querySelector<HTMLInputElement>('#productLinePrice')!;

    const cancelButton = () =>
      [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find(
        (button) => button.textContent?.trim() === 'common.cancel',
      )!;

    const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

    /**
     * Gives every panel the leave a browser gives it. jsdom draws no animation, so here a panel
     * told to close has left before the line that told it returns — and the case this is about, a
     * panel reopened while it is still leaving, could not happen. PrimeNG reads how long a leave
     * takes off the element's computed style, so that is where it is told.
     */
    function panelsTakeTimeToLeave(): void {
      const computed = window.getComputedStyle.bind(window);
      const animated: Record<string, string> = { animationDuration: '0.15s', animationDelay: '0s' };

      vi.spyOn(window, 'getComputedStyle').mockImplementation((element, pseudo) => {
        const style = computed(element, pseudo);

        return new Proxy(style, {
          get: (target, property) => {
            if (typeof property === 'string' && property in animated) return animated[property];

            const value: unknown = Reflect.get(target, property, target);

            return typeof value === 'function' ? value.bind(target) : value;
          },
        });
      });
    }

    /**
     * What every case that closes a dialog here stands on: the panel told to close is still in the
     * page, leaving. {@link panelsTakeTimeToLeave} leans on where PrimeNG reads a leave's length;
     * if that moves, the panel is gone at once and the case passes without ever meeting an opening
     * that follows a closing — as the first version of these did. Asserted after each close.
     */
    const panelStillLeaving = () => document.querySelector('[role="dialog"]') !== null;

    afterEach(() => vi.restoreAllMocks());

    it('starts untouched: no message, and an empty box', async () => {
      // A row opened to be corrected, the box left, and the dialog cancelled.
      const { host, dialog, pass, settle } = await open((h) =>
        h.editing.set(row(21_000, 21_233.14)),
      );
      const box = numberBox(priceInput());
      box.type('20500');
      box.leave();
      expect(dialog.priceForm.price().touched()).toBe(true);

      panelsTakeTimeToLeave();
      cancelButton().click();
      pass();
      expect(host.open()).toBe(false);
      expect(panelStillLeaving()).toBe(true);

      // The next pass: the piece that was waiting behind it, which nothing could price.
      host.editing.set(null);
      host.unpriced.set(RING);
      host.open.set(true);
      await settle();

      expect(dialogText()).not.toContain('is required');
      expect(dialog.priceForm.price().touched()).toBe(false);
      expect(dialog.priceForm.price().dirty()).toBe(false);
      expect(dialog.priceForm.price().value()).toBeNull();
      expect(priceInput().value).toBe('');
    });

    it('starts untouched when the box still had the focus as the dialog was closed', async () => {
      // Escape, or Enter on a row being corrected: the caret never left the box. The focus is
      // dropped as the form is cleared — left there, its blur would arrive after the clearing and
      // touch the next opening's empty box.
      const { host, dialog, pass, settle } = await open((h) =>
        h.editing.set(row(21_000, 21_233.14)),
      );
      numberBox(priceInput()).type('20500');
      expect(document.activeElement).toBe(priceInput());

      panelsTakeTimeToLeave();
      host.open.set(false);
      pass();
      expect(document.activeElement).not.toBe(priceInput());
      expect(panelStillLeaving()).toBe(true);

      host.editing.set(null);
      host.unpriced.set(RING);
      host.open.set(true);
      await settle();

      expect(dialogText()).not.toContain('is required');
      expect(dialog.priceForm.price().touched()).toBe(false);
      expect(dialog.priceForm.price().dirty()).toBe(false);
      expect(priceInput().value).toBe('');
    });

    it('is drawn closed without complaint, and then opens untouched', async () => {
      // As the till mounts it: closed, long before any piece. What clears the form looks at a
      // dialog that is not open — and this one never has been.
      const { host, dialog, settle } = await open((h) => {
        h.open.set(false);
        h.unpriced.set(RING);
      });
      expect(document.querySelector('[role="dialog"]')).toBeNull();

      host.open.set(true);
      await settle();

      expect(priceInput().value).toBe('');
      expect(dialogText()).not.toContain('is required');
      expect(dialog.priceForm.price().touched()).toBe(false);
    });

    it('still asks for the price once that opening has been pressed on an empty box', async () => {
      // The message the first case must not show is one this dialog does show: when it is true.
      const { host, pass, settle } = await open((h) => h.editing.set(row(21_000, 21_233.14)));

      panelsTakeTimeToLeave();
      cancelButton().click();
      pass();
      expect(host.open()).toBe(false);
      expect(panelStillLeaving()).toBe(true);

      host.editing.set(null);
      host.unpriced.set(RING);
      host.open.set(true);
      await settle();

      document.querySelector<HTMLButtonElement>('button[form="productLineForm"]')!.click();
      await settle();

      expect(host.saved).toEqual([]);
      expect(dialogText()).toContain('sale.unitPrice is required');
    });
  });

  describe('correcting a row already in the basket', () => {
    it('writes the typed price back over the row and keeps its label', async () => {
      isAnyAdmin.set(true);
      const { host, save } = await open((h) => h.editing.set(row(21_233.14, 21_233.14)));

      await save(21_000);

      expect(host.saved).toEqual([row(21_000, 21_233.14)]);
    });

    it('still lets an owner give a labelled piece away', async () => {
      // A piece thrown in for free is a real thing at a counter, and the server's own item
      // validator says so. The tenant priced this one; nothing here is a zero nobody chose.
      isAnyAdmin.set(true);
      const { host, save } = await open((h) => h.editing.set(row(21_233.14, 21_233.14)));

      await save(0);

      expect(host.saved).toEqual([row(0, 21_233.14)]);
    });

    it('does not take a price of nothing for a row that carries no label', async () => {
      // Priced by hand, or left without a label by a renewal that could not price it: the same
      // piece nothing prices, reopened.
      isAnyAdmin.set(true);
      const { host, save } = await open((h) => h.editing.set(row(21_000, null)));

      await save(0);

      expect(host.saved).toEqual([]);
    });
  });
});
