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
        { provide: LookupData, useValue: { tenantSettings: () => ({ sellerLatitudePercent: latitude() }) } },
      ],
    });
  });

  const limits = () => TestBed.inject(SellerLimits);

  it('makes the shop price the limit when no latitude is given', () => {
    // The default, and the whole point of it: 12.467 stays 12.467 in both directions.
    expect(limits().floorUnder(12_467)).toBe(12_467);
    expect(limits().ceilingOver(68_950)).toBe(68_950);
  });

  it('widens both directions by the same percentage', () => {
    latitude.set(10);

    expect(limits().floorUnder(12_467)).toBe(11_220.3);
    expect(limits().ceilingOver(68_950)).toBe(75_845);
  });

  it('rounds outward, so a figure the counter prints is a figure the server takes', () => {
    // 1000 at 66,667% lands on 333,333 and 1666,67. Nearest would print 333,33 as the floor and have
    // the server refuse it, which is the one place a rounding disagreement is guaranteed to be seen.
    latitude.set(66.667);

    expect(limits().floorUnder(1000)).toBe(333.33);
    expect(limits().ceilingOver(1000)).toBe(1666.67);
  });

  it('gives an owner no limit at all', () => {
    isAnyAdmin.set(true);
    latitude.set(10);

    expect(limits().floorUnder(12_467)).toBeNull();
    expect(limits().ceilingOver(68_950)).toBeNull();
  });

  it('has nothing to say about a line the shop never priced', () => {
    // A rate outage, or a valuable nothing quotes. A limit invented from a missing figure would
    // constrain somebody against a number the shop never stated.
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

    // The shop's own figure, which is the tighter answer. Guessing a latitude the shop may not have
    // would let a line through that the server then refuses.
    expect(TestBed.inject(SellerLimits).floorUnder(12_467)).toBe(12_467);
  });
});
