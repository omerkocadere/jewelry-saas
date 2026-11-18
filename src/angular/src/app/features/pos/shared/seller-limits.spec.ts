import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { LookupData } from '@core/data/lookup-data';
import { SessionStore } from '@core/state';
import { beforeEach, describe, expect, it } from 'vitest';
import { SellerLimits } from './seller-limits';

/**
 * The client half of `SalePolicy`, and the half that has to agree with it to the kuruş.
 *
 * <p>The counter reads its limit off this and the server refuses off the other. Round them apart and
 * the one figure the screen prints as allowed comes back rejected — on the line the seller was
 * reading it from.</p>
 */
describe('SellerLimits', () => {
  const isAnyAdmin = signal(false);
  const latitude = signal(0);

  beforeEach(() => {
    isAnyAdmin.set(false);
    latitude.set(0);

    TestBed.configureTestingModule({
      providers: [
        { provide: SessionStore, useValue: { isAnyAdmin } },
        {
          provide: LookupData,
          useValue: { tenantSettings: () => ({ sellerLatitudePercent: latitude() }) },
        },
      ],
    });
  });

  const limits = () => TestBed.inject(SellerLimits);

  it('makes the tenant price the limit when no latitude is given', () => {
    // The default, and the whole point of it: 12.467 stays 12.467 in both directions.
    expect(limits().floorUnder(12_467)).toBe(12_467);
    expect(limits().ceilingOver(68_950)).toBe(68_950);
  });

  it('widens both directions by the same percentage', () => {
    latitude.set(10);

    expect(limits().floorUnder(12_467)).toBe(11_220.3);
    expect(limits().ceilingOver(68_950)).toBe(75_845);
  });

  it('works the floor from the label the counter printed, which is the one the server judges', () => {
    // A piece worth 12.467,114 is labelled ₺12.467,11, and that printed figure is what a basket line
    // carries here and what `PriceLines.ForProduct` hands the server's policy. Less 10% it is
    // 11.220,399, floored by both to 11.220,39. Worked from the unrounded label the server held
    // 11.220,40, and refused a seller the floor this printed.
    latitude.set(10);

    expect(limits().floorUnder(12_467.11)).toBe(11_220.39);
  });

  it('rounds outward, so a figure the counter prints is a figure the server takes', () => {
    // 1000 at 66,667% lands on 333,333 and 1666,67. Nearest would print 333,33 as the floor and have
    // the server refuse it, which is the one place a rounding disagreement is guaranteed to be seen.
    latitude.set(66.667);

    expect(limits().floorUnder(1000)).toBe(333.33);
    expect(limits().ceilingOver(1000)).toBe(1666.67);
  });

  it('does not lose a kuruş to the arithmetic itself', () => {
    // Every one of these is exact in the server's `decimal` and inexact in a double: 0,29 × 100 is
    // 28,999999999999996, and flooring that hands the counter a limit a kuruş under the tenant's own
    // price — at latitude zero, where the floor is supposed to BE the price. Nothing about it needs a
    // latitude to go wrong, which is why the first two are at the default.
    expect(limits().floorUnder(0.29)).toBe(0.29);
    expect(limits().ceilingOver(0.07)).toBe(0.07);

    latitude.set(10);
    expect(limits().floorUnder(4850.3)).toBe(4365.27);
    expect(limits().ceilingOver(4850.3)).toBe(5335.33);
  });

  it('gives an owner no limit at all', () => {
    isAnyAdmin.set(true);
    latitude.set(10);

    expect(limits().floorUnder(12_467)).toBeNull();
    expect(limits().ceilingOver(68_950)).toBeNull();
  });

  it('has nothing to say about a line the tenant never priced', () => {
    // A rate outage, or a valuable nothing quotes. A limit invented from a missing figure would
    // constrain somebody against a number the tenant never stated.
    expect(limits().floorUnder(null)).toBeNull();
    expect(limits().ceilingOver(undefined)).toBeNull();
  });

  it('falls back to no latitude while the settings have not arrived', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      providers: [
        { provide: SessionStore, useValue: { isAnyAdmin: signal(false) } },
        { provide: LookupData, useValue: { tenantSettings: () => null } },
      ],
    });

    // The tenant's own figure, which is the tighter answer. Guessing a latitude the tenant may not have
    // would let a line through that the server then refuses.
    expect(TestBed.inject(SellerLimits).floorUnder(12_467)).toBe(12_467);
  });
});
