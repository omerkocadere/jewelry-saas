import { TenderKind, ValuableKind } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import {
  isPaymentRail,
  kindLabelKey,
  tenderIcon,
  tenderTone,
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

/**
 * The other half of the icon. Because the shapes above are shared per substance on purpose, tone is
 * the only thing standing between "Gram Altın" and "Gram Gümüş" on the grid — the two buttons were
 * literally the same picture until it existed, which is the bug this block exists to keep fixed.
 */
describe('tenderTone', () => {
  it('separates the two metals that share a shape', () => {
    expect(tenderIcon('GoldBar')).toBe(tenderIcon('SilverBar'));
    expect(tenderTone('GoldBar')).not.toBe(tenderTone('SilverBar'));

    expect(tenderIcon('ScrapGold')).toBe(tenderIcon('ScrapSilver'));
    expect(tenderTone('ScrapGold')).not.toBe(tenderTone('ScrapSilver'));
  });

  it('gives one metal one tone, whatever shape it arrives in', () => {
    // A drawer of gold reads as gold whether it walked in as hurda, as a coin or as a bar.
    expect(tenderTone('ScrapGold')).toBe(tenderTone('GoldBar'));
    expect(tenderTone('GoldCoin')).toBe(tenderTone('GoldBar'));
    expect(tenderTone('ScrapSilver')).toBe(tenderTone('SilverBar'));
  });

  it('gives each of the three money buttons its own tone', () => {
    // They sit next to each other in the grid. Falling through to Cash's green — which is what
    // `tenderValuableKind` alone would have done, since both rails are made of cash — would have
    // painted all three the same and undone the reason for tinting them at all.
    const money = ['Cash', 'CreditCard', 'BankTransfer'] as const;
    const tones = money.map(tenderTone);

    expect(new Set(tones).size).toBe(money.length);
  });

  it('never leaves a tender untinted', () => {
    // The same shape of regression `tenderValuableKind` guards: a kind added to the enum and not to
    // either tone map would silently rejoin the pile of identical grey buttons.
    for (const tender of Object.values(TenderKind)) {
      expect(tenderTone(tender)).not.toBe('');
    }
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
