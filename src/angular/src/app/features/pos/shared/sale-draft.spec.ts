import { TenderKind, ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  isPaymentRail,
  kindLabelKey,
  tenderIcon,
  tenderValuableKind,
  TENDER_ORDER,
} from './sale-draft';

/**
 * The tender vocabulary, which is where a POS bug hides best: nothing here fails loudly. A tender
 * mapped to the wrong substance still saves, still balances, and puts the metal in the wrong drawer.
 */
describe('tenderValuableKind', () => {
  it.each([
    ['ScrapGold', 'ScrapGold'],
    ['GoldCoin', 'GoldCoin'],
    ['GoldBar', 'GoldBar'],
    ['ScrapSilver', 'ScrapSilver'],
    ['SilverBar', 'SilverBar'],
  ] as const)('%s is booked as %s', (tender, substance) => {
    expect(tenderValuableKind(tender)).toBe(substance);
  });

  it.each(['Cash', 'CreditCard', 'BankTransfer'] as const)('%s is money', (tender) => {
    expect(tenderValuableKind(tender)).toBe('Cash');
  });

  it('never leaves a metal tender to fall through to cash', () => {
    // The regression this file exists for. `SilverBar` was added to the enum and a switch's
    // `default` quietly answered "cash" — the dialog asked which currency an ingot was in.
    const metals = Object.values(TenderKind).filter((k) => !isPaymentRail(k) && k !== 'Cash');

    for (const tender of metals) {
      expect(tenderValuableKind(tender)).not.toBe('Cash');
    }
  });

  it('covers every tender the enum declares', () => {
    const kinds = Object.values(TenderKind) as TenderKind[];

    expect([...TENDER_ORDER].sort()).toEqual([...kinds].sort());

    for (const tender of kinds) {
      expect(Object.values(ValuableKind) as ValuableKind[]).toContain(tenderValuableKind(tender));
    }
  });
});

describe('tenderIcon', () => {
  it('gives a substance the icon its own metal already has', () => {
    // One drawer of gold cannot show a coin on one basket and something else on the other.
    expect(tenderIcon('GoldBar')).toBe(tenderIcon('SilverBar'));
    expect(tenderIcon('ScrapGold')).toBe(tenderIcon('ScrapSilver'));
  });

  it('gives the payment rails their own', () => {
    expect(tenderIcon('CreditCard')).toBe('pi-credit-card');
    expect(tenderIcon('BankTransfer')).toBe('pi-building-columns');
  });
});

describe('kindLabelKey', () => {
  it('names a substance the same on both baskets', () => {
    // The items basket holds a `ValuableKind` and the tenders basket a `TenderKind`; the same
    // substance has to reach the same key or one grid calls it something the other does not.
    expect(kindLabelKey('SilverBar' as ValuableKind)).toBe(kindLabelKey('SilverBar' as TenderKind));
    expect(kindLabelKey('ScrapSilver' as ValuableKind)).toBe('sale.tenderKind.ScrapSilver');
  });
});
