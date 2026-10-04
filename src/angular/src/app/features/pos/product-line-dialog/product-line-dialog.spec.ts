import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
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

  beforeEach(() => {
    isAnyAdmin.set(false);

    TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: SessionStore, useValue: { isAnyAdmin } },
        { provide: LookupData, useValue: { tenantSettings: () => ({ sellerLatitudePercent: 0 }) } },
      ],
    });
  });

  /** The dialog, open on whatever `arrange` put in front of it. */
  async function open(arrange: (host: HostComponent) => void) {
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
      /** Types `price` in the box and presses the dialog's own button. */
      save: async (price: number) => {
        dialog.priceForm.price().value.set(price);
        await submit(dialog.priceForm);
        fixture.detectChanges();
        await fixture.whenStable();
      },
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

  describe('correcting a row already in the basket', () => {
    it('writes the typed price back over the row and keeps its label', async () => {
      isAnyAdmin.set(true);
      const { host, save } = await open((h) => h.editing.set(row(21_233.14, 21_233.14)));

      await save(21_000);

      expect(host.saved).toEqual([row(21_000, 21_233.14)]);
    });

    it('still lets an owner give a labelled piece away', async () => {
      // A piece thrown in for free is a real thing at a counter, and the server's own item
      // validator says so. The shop priced this one; nothing here is a zero nobody chose.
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
