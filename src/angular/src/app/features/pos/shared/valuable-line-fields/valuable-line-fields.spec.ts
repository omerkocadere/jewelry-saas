import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import type { DisplayCurrency, PriceBasis, ValuableKind } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { describe, expect, it } from 'vitest';
import { SellerLimits } from '../seller-limits';
import {
  standardAgainst,
  ValuableLineFields,
  type LineQuote,
  type StandardAgainstInput,
} from './valuable-line-fields';

/** A 2,60 gr hurda line the tenant values at 3.990 ₺ the gram — 10.374 ₺ for the lot. */
const HURDA: StandardAgainstInput = {
  unitPrice: 3990,
  quantity: 2.6,
  agreed: 10374,
  isLot: false,
  buying: true,
};

const against = (over: Partial<StandardAgainstInput>) => standardAgainst({ ...HURDA, ...over });

describe('standardAgainst — is there anything to say, and anything to tap', () => {
  it('says nothing while the box already holds the tenant own figure', () => {
    expect(against({})).toBeNull();
  });

  it('says nothing when the line has no quantity to price', () => {
    expect(against({ quantity: null, agreed: null })).toBeNull();
    expect(against({ quantity: 0, agreed: null })).toBeNull();
  });

  it('says nothing when nothing quotes the valuable', () => {
    expect(against({ unitPrice: null, agreed: null })).toBeNull();
  });

  it('offers the way back over an empty box, with no gain to state', () => {
    // The corner this exists for: clearing the price marks the field dirty, a dirty field is never
    // refilled from the feed, and without an offer here the tenant's own number is unreachable.
    expect(against({ agreed: null })).toEqual({ standard: 10374, gain: null, offer: 3990 });
  });
});

describe('standardAgainst — the gain is read from the seller side of the counter', () => {
  it('counts metal taken in under its worth as a gain', () => {
    expect(against({ agreed: 10000 })?.gain).toBe(374);
  });

  it('counts metal let go under its worth as a loss', () => {
    expect(against({ agreed: 10000, buying: false })?.gain).toBe(-374);
  });

  it('counts metal let go over its worth as a gain', () => {
    expect(against({ agreed: 10800, buying: false })?.gain).toBe(426);
  });
});

describe('standardAgainst — the offer is the box own figure, so a tap makes the number come true', () => {
  it('offers one unit price while the box means one unit', () => {
    const line = against({ agreed: 10000 });

    expect(line?.standard).toBe(10374);
    expect(line?.offer).toBe(3990);
  });

  it('offers the lot money while the box means the whole line', () => {
    // Under `Lot` the printed figure and the figure a tap writes are the same number, which is the
    // whole point: the box is the line's money there, not one gram's.
    const line = against({ agreed: 10000, isLot: true });

    expect(line?.standard).toBe(10374);
    expect(line?.offer).toBe(10374);
  });

  it('offers a rate times a quantity, never a lot price divided back', () => {
    // A milyem is a price per gram. Three grams at 3.990 is 11.970 whatever basis the counter
    // settled on, and reading the standard off the agreed lot price would make it the counter own
    // number said back at them.
    expect(against({ quantity: 3, agreed: 9000, isLot: true })?.standard).toBe(11970);
  });
});

/** A new çeyrek line as a dialog hands it down, with the quote's readings set by the test. */
@Component({
  imports: [ValuableLineFields],
  template: `<app-valuable-line-fields
    [quantity]="line.quantity"
    [basis]="line.basis"
    [price]="line.price"
    [kind]="kind"
    [currency]="currency"
    [quote]="quote"
  />`,
})
class HostComponent {
  readonly kind: ValuableKind = 'GoldCoin';
  readonly currency: DisplayCurrency = 'TRY';

  readonly line = form(
    signal({
      quantity: 1 as number | null,
      basis: 'PerUnit' as PriceBasis,
      price: null as number | null,
    }),
  );

  readonly isQuoting = signal(false);
  readonly isLapsed = signal(false);
  readonly quoteFailed = signal(false);
  retries = 0;

  /**
   * The line's quote as the fields are handed it: a çeyrek nothing has answered for, with the three
   * readings a test sets and a retry it counts.
   */
  readonly quote: LineQuote = {
    pricedAtPar: signal(false),
    rate: signal(null),
    isQuoting: this.isQuoting,
    isLapsed: this.isLapsed,
    failed: this.quoteFailed,
    standardUnitPrice: signal(null),
    retry: () => {
      this.retries++;
    },
  };
}

/**
 * The sentence under the price box. "Kur yok — fiyatı elle girin" is an instruction, so it may only
 * be said when it is true: a basket whose lock has merely run out is renewed, not priced by hand.
 */
describe('ValuableLineFields — what stands under the price box', () => {
  async function draw(
    readings: { isQuoting?: boolean; isLapsed?: boolean; quoteFailed?: boolean } = {},
  ) {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        // An owner: no ceiling to draw, and nothing here is about one.
        { provide: SellerLimits, useValue: { ceilingOver: () => null } },
      ],
    }).compileComponents();

    const fixture = TestBed.createComponent(HostComponent);
    fixture.componentInstance.isQuoting.set(readings.isQuoting ?? false);
    fixture.componentInstance.isLapsed.set(readings.isLapsed ?? false);
    fixture.componentInstance.quoteFailed.set(readings.quoteFailed ?? false);
    fixture.detectChanges();
    await fixture.whenStable();

    return fixture;
  }

  const render = async (readings: Parameters<typeof draw>[0]) =>
    ((await draw(readings)).nativeElement as HTMLElement).textContent ?? '';

  it('says the price could not be read, with the way to ask again, and does not ask for one typed by hand', async () => {
    const fixture = await draw({ quoteFailed: true });
    const element = fixture.nativeElement as HTMLElement;

    expect(element.textContent).toContain('sale.quoteFailed');
    expect(element.textContent).not.toContain('sale.noQuote');
    expect(element.textContent).not.toContain('sale.quoting');

    element.querySelector<HTMLButtonElement>('app-load-error button')!.click();

    expect(fixture.componentInstance.retries).toBe(1);
    // The price box is still there to type in.
    expect(element.querySelector('#linePrice')).not.toBeNull();
  });

  it('says a lapsed rate before a failed ask: the way out of that one is a renewal', async () => {
    const text = await render({ isLapsed: true, quoteFailed: true });

    expect(text).toContain('rate.lockExpired');
    expect(text).not.toContain('sale.quoteFailed');
  });

  it('says the rate has lapsed, and does not ask for a price typed by hand', async () => {
    const text = await render({ isLapsed: true });

    expect(text).toContain('rate.lockExpired');
    expect(text).not.toContain('sale.noQuote');
    expect(text).not.toContain('sale.quoting');
  });

  it('asks for a price typed by hand when nothing quotes and nothing has lapsed', async () => {
    const text = await render({});

    expect(text).toContain('sale.noQuote');
    expect(text).not.toContain('rate.lockExpired');
  });

  it('says the price is on its way while it is', async () => {
    const text = await render({ isQuoting: true });

    expect(text).toContain('sale.quoting');
    expect(text).not.toContain('sale.noQuote');
    expect(text).not.toContain('rate.lockExpired');
  });
});
