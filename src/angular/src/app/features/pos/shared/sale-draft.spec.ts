import { HttpErrorResponse } from '@angular/common/http';
import {
  TenderKind,
  ValuableKind,
  type DisplayCurrency,
  type RateLockDto,
  type VaultSummaryDto,
} from '@core/api/models';
import { signal } from '@angular/core';
import { RateLockLapsed, recordLapse } from '@shared/pricing/rate-lock';
import { kindIcon, type ValuableRef } from '@shared/valuables/valuable';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import {
  cardSettlement,
  tenderSettles,
  fineGramsOf,
  isAtLabel,
  monthlyInstalmentOf,
  opensOnAQuote,
  pricedByHand,
  settlesAtABank,
  round,
  tenderIcon,
  tenderTone,
  tenderValuableKind,
  SaleDraft,
  TENDER_ORDER,
  type DraftItem,
  type DraftTender,
  type ScannedPiece,
} from './sale-draft';

/**
 * For the baskets below, which are about lines, drawers and kinds and never about the rate. One
 * that asks for a lock is refused: it runs on none, rather than on a lock nobody meant it to have.
 */
const noLock = (): Promise<RateLockDto> =>
  Promise.reject(new Error('this spec opens no rate lock'));

/**
 * The tender vocabulary, which is where a POS bug hides best: nothing here fails loudly. A tender
 * mapped to the wrong substance still saves, still balances, and puts the metal in the wrong drawer.
 */
describe('tenderValuableKind', () => {
  it.each([
    ['Gold', 'Gold'],
    ['GoldCoin', 'GoldCoin'],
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
    const metals = Object.values(TenderKind).filter((k) => !settlesAtABank(k) && k !== 'Cash');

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
    expect(tenderIcon('Gold')).toBe(kindIcon('Gold'));
    expect(tenderIcon('GoldCoin')).toBe(kindIcon('GoldCoin'));
    expect(tenderIcon('SilverBar')).toBe(kindIcon('SilverBar'));
  });

  it('gives the payment rails their own', () => {
    expect(tenderIcon('CreditCard')).toBe('pi-credit-card');
    expect(tenderIcon('BankTransfer')).toBe('pi-building-columns');
  });
});

/**
 * The other half of the icon. Because the shapes above are shared per substance on purpose, tone is
 * the only thing standing between "Altın" and "Gümüş Külçe" on the grid — the two buttons were
 * literally the same picture until it existed, which is the bug this block exists to keep fixed.
 */
describe('tenderTone', () => {
  it('separates the two metals that share a shape', () => {
    expect(tenderIcon('Gold')).toBe(tenderIcon('SilverBar'));
    expect(tenderTone('Gold')).not.toBe(tenderTone('SilverBar'));
  });

  it('gives one metal one tone, whatever shape it arrives in', () => {
    // A drawer of gold reads as gold whether it walked in by the gram or as a coin.
    expect(tenderTone('GoldCoin')).toBe(tenderTone('Gold'));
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

/**
 * The one rule in this file that has a second copy on the other side of the wire.
 *
 * <p>Every figure here is also computed by C# `decimal` arithmetic under
 * `MidpointRounding.AwayFromZero`, and the two have to land on the same number: this is what the
 * seller reads off the phone and says out loud, and the backend writes its own from the same money
 * at the same rate. A disagreement is not a rendering glitch — it is the counter and the fiş stating
 * different debts about a sale the customer has just agreed to.</p>
 */
describe('round', () => {
  it.each([
    [2.345, 2.35],
    [2.344, 2.34],
    [0.005, 0.01],
    [1.005, 1.01],
    [10.235, 10.24],
    [1.0049, 1.0],
  ])('rounds %d to %d, the way Math.Round(…, AwayFromZero) does', (input, expected) => {
    expect(round(input)).toBe(expected);
  });

  it.each([
    [-2.345, -2.35],
    [-0.005, -0.01],
    [-1.005, -1.01],
    [-10.235, -10.24],
  ])('rounds %d away from zero, not toward +infinity', (input, expected) => {
    // The regression. `Math.round(-234.5)` is -234, so the old implementation answered -2.34 where
    // the backend answers -2.35. Negatives are not an edge case at this counter — every purchase
    // fiş, the whole hurda side of the trade, leaves a negative residual.
    expect(round(input)).toBe(expected);
  });

  it('is symmetric about zero', () => {
    for (const value of [2.345, 0.005, 1.005, 7.105, 123.456]) {
      expect(round(-value)).toBe(-round(value));
    }
  });

  it('leaves a two-decimal quantity exactly where it was', () => {
    // vault-stock subtracts basket quantities from drawer balances. Every stored quantity is (18,2)
    // or (9,2), so a remainder left at 7.100000000000001 refuses a line for 7,10 the drawer covers.
    expect(round(7.1 + 0.0)).toBe(7.1);
    expect(round(10.3 - 3.2)).toBe(7.1);
    expect(round(0.1 + 0.2)).toBe(0.3);
  });
});

describe('fineGramsOf', () => {
  it('mirrors FineGramsOf at three decimals', () => {
    // The worked figure from LedgerResidualTests: 10.000 TL at 6.625,67 a gram is 1,509 g.
    expect(fineGramsOf(10_000, 6_625.67)).toBe(1.509);
  });

  it('keeps a debt the tenant owes on the tenant"s side of zero', () => {
    // Signed, exactly as ValuationMath.FineGramsOf is. Dropping the sign here would turn a debt the
    // tenant owes into one it is owed, and the result is a valid number nothing downstream can catch.
    expect(fineGramsOf(-10_000, 6_625.67)).toBe(-1.509);
  });

  it('rounds a boundary away from zero on both sides', () => {
    expect(fineGramsOf(1000.5, 100)).toBe(10.005);
    expect(fineGramsOf(-1000.5, 100)).toBe(-10.005);
    expect(fineGramsOf(10.0005, 1)).toBe(10.001);
    expect(fineGramsOf(-10.0005, 1)).toBe(-10.001);
  });
});

/**
 * Which drawer a fiş sells out of, picked with no seller input where there is only one honest
 * answer, and never taken away from them once they have picked one themselves.
 */
describe('SaleDraft vault selection', () => {
  const vault = (id: number, isStoreDefault = false, storeId = 1): VaultSummaryDto => ({
    id,
    name: `Vault ${id}`,
    code: null,
    kind: 'Drawer',
    currency: null,
    storeId,
    storeName: 'Store',
    isActive: true,
    isStoreDefault,
    holdings: [],
    totalPureGold: 0,
    isTotalPureGoldComplete: true,
    totalPureSilver: 0,
    isTotalPureSilverComplete: true,
    rates: [],
  });

  const draftOver = (vaults: () => VaultSummaryDto[]) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults, noLock);

  it('starts null while no vault has loaded', () => {
    const vaults = signal<VaultSummaryDto[]>([]);

    expect(draftOver(() => vaults()).vaultId()).toBeNull();
  });

  it('starts on the store’s kasa once the list arrives, not on whichever drawer sorts first', () => {
    const vaults = signal<VaultSummaryDto[]>([]);
    const basket = draftOver(() => vaults());

    vaults.set([vault(1), vault(2, true)]);

    expect(basket.vaultId()).toBe(2);
  });

  it('asks rather than guesses when the list spans two stores', () => {
    // An admin sees every branch's kasa; the first one alphabetically is not where they are standing.
    const basket = draftOver(() => [vault(1, true), vault(2, true)]);

    expect(basket.vaultId()).toBeNull();
  });

  it('lets the seller override the default and keeps their pick across a reload', () => {
    const vaults = signal<VaultSummaryDto[]>([vault(1, true), vault(2)]);
    const basket = draftOver(() => vaults());
    expect(basket.vaultId()).toBe(1);

    basket.vaultId.set(2);
    // A fresh array with the same drawers — the same shape a `vaultsResource.reload()` produces.
    vaults.set([vault(1, true), vault(2)]);

    expect(basket.vaultId()).toBe(2);
  });

  it('falls back to the kasa once the picked drawer is no longer in the list', () => {
    const vaults = signal<VaultSummaryDto[]>([vault(1, true), vault(2)]);
    const basket = draftOver(() => vaults());

    basket.vaultId.set(2);
    // Vault 2 closed, or the seller lost access to it — same trigger, either way.
    vaults.set([vault(1, true), vault(3)]);

    expect(basket.vaultId()).toBe(1);
  });
});

/**
 * Which drawer a piece is sold through. A piece sells only through a drawer in its own store — the
 * server refuses the rest — so an admin whose till opened on no drawer at all was told "bu kasanın
 * mağazasında değil" about every piece they scanned or handed over from product detail.
 */
describe('SaleDraft drawerFor', () => {
  const vault = (id: number, storeId: number, isStoreDefault = false): VaultSummaryDto => ({
    id,
    name: `Vault ${id}`,
    code: null,
    kind: 'Drawer',
    currency: null,
    storeId,
    storeName: `Store ${storeId}`,
    isActive: true,
    isStoreDefault,
    holdings: [],
    totalPureGold: 0,
    isTotalPureGoldComplete: true,
    totalPureSilver: 0,
    isTotalPureSilverComplete: true,
    rates: [],
  });

  // An admin across two branches: Avcılar (2) has its kasa and a side drawer, Kuyumcukent (1) its kasa.
  const AVCILAR_KASA = vault(18, 2, true);
  const AVCILAR_SIDE = vault(17, 2);
  const KUYUMCUKENT_KASA = vault(19, 1, true);
  const acrossTwoStores = () => [AVCILAR_KASA, AVCILAR_SIDE, KUYUMCUKENT_KASA];

  const draftOver = (vaults: () => VaultSummaryDto[], remembered: number | null = null) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), vaults, noLock, () => remembered);

  const cash: DraftTender = {
    tenderKind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: 100,
    basis: 'PerUnit',
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'Nakit',
  };

  it('names the piece’s own store kasa when the till has no drawer yet', () => {
    const basket = draftOver(acrossTwoStores);
    expect(basket.vaultId()).toBeNull();

    expect(basket.drawerFor(1, 'reader')?.id).toBe(KUYUMCUKENT_KASA.id);
    expect(basket.drawerFor(1, 'handedOver')?.id).toBe(KUYUMCUKENT_KASA.id);
  });

  it('asks and never chooses — the till moves only when the caller writes it', () => {
    const basket = draftOver(acrossTwoStores);

    basket.drawerFor(1, 'handedOver');

    expect(basket.vaultId()).toBeNull();
  });

  it('keeps the chosen drawer for a piece from its own store, kasa or not', () => {
    const basket = draftOver(acrossTwoStores);
    basket.vaultId.set(AVCILAR_SIDE.id);

    expect(basket.drawerFor(2, 'reader')?.id).toBe(AVCILAR_SIDE.id);
    expect(basket.drawerFor(2, 'handedOver')?.id).toBe(AVCILAR_SIDE.id);
  });

  it('never moves a chosen drawer for a scanned or typed piece from another store', () => {
    // The seller is standing at that counter; a piece recorded elsewhere is the refusal, not a cue.
    const basket = draftOver(acrossTwoStores);
    basket.vaultId.set(AVCILAR_KASA.id);

    expect(basket.drawerFor(1, 'reader')?.id).toBe(AVCILAR_KASA.id);
    expect(basket.drawerFor(1, 'typed')?.id).toBe(AVCILAR_KASA.id);
  });

  it('moves an empty till to a handed-over piece’s store', () => {
    // "Satış ekranında devam et" names the piece, not the counter — as the quick sale does.
    const basket = draftOver(acrossTwoStores);
    basket.vaultId.set(AVCILAR_KASA.id);

    expect(basket.drawerFor(1, 'handedOver')?.id).toBe(KUYUMCUKENT_KASA.id);
  });

  it('keeps the drawer once the basket holds anything, handed over or not', () => {
    const basket = draftOver(acrossTwoStores);
    basket.vaultId.set(AVCILAR_KASA.id);
    basket.addTender(cash);

    expect(basket.drawerFor(1, 'handedOver')?.id).toBe(AVCILAR_KASA.id);
  });

  it('names none when the piece’s store gives no single answer', () => {
    const vaults = () => [KUYUMCUKENT_KASA, AVCILAR_KASA, vault(30, 3), vault(31, 3)];

    expect(draftOver(vaults).drawerFor(3, 'reader')).toBeNull();
    // The drawer this counter last sold from, when it is one of that store's.
    expect(draftOver(vaults, 31).drawerFor(3, 'reader')?.id).toBe(31);
  });

  it('names none when no drawer of the piece’s store is on the list', () => {
    expect(draftOver(acrossTwoStores).drawerFor(9, 'handedOver')).toBeNull();
  });
});

/**
 * Correcting a row, which is the half of basket editing that has no loud failure mode: a line
 * written back to the wrong slot still adds up, and a duplicate check that counts a row against
 * itself simply refuses a save with nothing on screen to explain it.
 */
describe('SaleDraft editing', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const product = (productId: number, price: number): DraftItem => ({
    productId,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    labelPrice: price,
    productKind: 'Gold',
    description: null,
    label: `P-${productId}`,
  });

  const cash = (price: number): DraftTender => ({
    tenderKind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'Nakit',
  });

  it('writes a corrected row back into the slot it came from', () => {
    const basket = draft();
    basket.addItem(product(1, 100));
    basket.addItem(product(2, 200));
    basket.addItem(product(3, 300));

    basket.updateItem(1, { ...product(2, 250), label: 'P-2 revised' });

    // Position is the point: appending instead would shuffle the list under the seller's thumb
    // every time they corrected a price.
    expect(basket.items().map((l) => l.productId)).toEqual([1, 2, 3]);
    expect(basket.items()[1].price).toBe(250);
    expect(basket.itemsTotal()).toBe(650);
  });

  it('leaves every other row untouched', () => {
    const basket = draft();
    const first = product(1, 100);
    basket.addItem(first);
    basket.addItem(product(2, 200));

    basket.updateItem(1, product(2, 999));

    expect(basket.items()[0]).toBe(first);
  });

  it('corrects a tender in place and moves the residual with it', () => {
    const basket = draft();
    basket.addItem(product(1, 500));
    basket.addTender(cash(300));

    expect(basket.currentAccountAmount()).toBe(200);

    basket.updateTender(0, cash(500));

    expect(basket.tenders()).toHaveLength(1);
    expect(basket.isSettled()).toBe(true);
  });

  it('reports a piece already in the basket, and only that piece', () => {
    const basket = draft();
    basket.addItem(product(7, 100));
    basket.addItem(product(8, 100));

    // What the scan check asks on the way in. Editing a line never asks it: the product-line dialog
    // reopens a row it already holds and emits it back, so nothing is ever scanned twice.
    expect(basket.hasProduct(7)).toBe(true);
    expect(basket.hasProduct(9)).toBe(false);
  });
});

/**
 * Folding rows that say the same thing twice.
 *
 * <p>The screenshot this came from: 772 lira taken, then 13 by havale, then the last lira of change
 * — and the basket printed "Nakit" twice with a havale between them. The failure mode on the other
 * side is the dangerous one, so most of what is pinned here is what must *not* fold.</p>
 */
describe('SaleDraft coalescing', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const tender = (over: Partial<DraftTender> = {}): DraftTender => ({
    tenderKind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: 100,
    basis: 'PerUnit',
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'Nakit',
    ...over,
  });

  const product = (productId: number, price: number): DraftItem => ({
    productId,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    labelPrice: price,
    productKind: 'Gold',
    description: null,
    label: `P-${productId}`,
  });

  const scrap = (over: Partial<DraftItem> = {}): DraftItem => ({
    productId: null,
    kind: 'Gold',
    currency: null,
    purity: '22K',
    goldCoinId: null,
    quantity: 10,
    basis: 'PerUnit',
    price: 4000,
    labelPrice: null,
    productKind: null,
    description: null,
    label: 'Hurda Altın · 22 Ayar',
    ...over,
  });

  it('adds two cash payments into one row', () => {
    const basket = draft();
    basket.addTender(tender({ quantity: 772 }));
    basket.addTender(tender({ quantity: 1 }));

    expect(basket.tenders()).toHaveLength(1);
    expect(basket.tenders()[0].quantity).toBe(773);
    expect(basket.tendersTotal()).toBe(773);
  });

  it('keeps the folded row where the first of them was', () => {
    const basket = draft();
    basket.addTender(tender({ quantity: 772 }));
    basket.addTender(tender({ tenderKind: 'BankTransfer', quantity: 13, settlementVaultId: 4 }));
    basket.addTender(tender({ quantity: 1 }));

    expect(basket.tenders().map((line) => line.tenderKind)).toEqual(['Cash', 'BankTransfer']);
    expect(basket.tenders()[0].quantity).toBe(773);
  });

  it('never folds the three money instruments together', () => {
    // All three are made of cash and all three are lira — `tenderValuableKind` maps every one of
    // them to `Cash`. Only `tenderKind` tells them apart, and the tenant is owed by three different
    // parties depending on which it was.
    const basket = draft();
    basket.addTender(tender({ tenderKind: 'Cash' }));
    basket.addTender(tender({ tenderKind: 'BankTransfer', settlementVaultId: 4 }));
    basket.addTender(
      tender({
        tenderKind: 'CreditCard',
        card: { instalments: 1, commissionRate: 0, bearer: 'Store' },
      }),
    );

    expect(basket.tenders()).toHaveLength(3);
  });

  it('keeps two card runs apart when the instalments differ', () => {
    const basket = draft();
    basket.addTender(
      tender({
        tenderKind: 'CreditCard',
        card: { instalments: 3, commissionRate: 0, bearer: 'Store' },
      }),
    );
    basket.addTender(
      tender({
        tenderKind: 'CreditCard',
        card: { instalments: 6, commissionRate: 0, bearer: 'Store' },
      }),
    );

    expect(basket.tenders()).toHaveLength(2);
  });

  it('keeps two havales apart when they landed in different accounts', () => {
    const basket = draft();
    basket.addTender(tender({ tenderKind: 'BankTransfer', settlementVaultId: 4 }));
    basket.addTender(tender({ tenderKind: 'BankTransfer', settlementVaultId: 9 }));

    expect(basket.tenders()).toHaveLength(2);
  });

  it('keeps two currencies apart', () => {
    const basket = draft();
    basket.addTender(tender({ currency: 'TRY' }));
    basket.addTender(tender({ currency: 'USD', label: 'Nakit · Dolar' }));

    expect(basket.tenders()).toHaveLength(2);
  });

  it('folds two lots of the same scrap at the same price', () => {
    const basket = draft();
    basket.addItem(scrap({ quantity: 10 }));
    basket.addItem(scrap({ quantity: 5 }));

    expect(basket.items()).toHaveLength(1);
    expect(basket.items()[0].quantity).toBe(15);
    expect(basket.itemsTotal()).toBe(60_000);
  });

  it('never blends two prices into an average nobody typed', () => {
    const basket = draft();
    basket.addItem(scrap({ quantity: 10, price: 4000 }));
    basket.addItem(scrap({ quantity: 5, price: 4100 }));

    expect(basket.items()).toHaveLength(2);
    expect(basket.itemsTotal()).toBe(60_500);
  });

  it('keeps two karats apart', () => {
    const basket = draft();
    basket.addItem(scrap({ purity: '22K' }));
    basket.addItem(scrap({ purity: '14K', label: 'Hurda Altın · 14 Ayar' }));

    expect(basket.items()).toHaveLength(2);
  });

  it('never folds two barcoded pieces', () => {
    // `lineTotal` ignores a product row's quantity, so a fold here would count two pieces and
    // charge for one.
    const basket = draft();
    basket.addItem(product(1, 100));
    basket.addItem(product(2, 100));

    expect(basket.items()).toHaveLength(2);
    expect(basket.itemsTotal()).toBe(200);
  });

  it('folds a corrected row into the twin the correction created', () => {
    // Editing is the other way a duplicate appears, and the seller who just made the two rows
    // match means them to be one row for the same reason they would have on the way in.
    const basket = draft();
    basket.addTender(tender({ quantity: 772 }));
    basket.addTender(tender({ currency: 'USD', quantity: 1, label: 'Nakit · Dolar' }));

    basket.updateTender(1, tender({ quantity: 1 }));

    expect(basket.tenders()).toHaveLength(1);
    expect(basket.tenders()[0].quantity).toBe(773);
  });

  it('leaves the rows it does not fold identical, not copies', () => {
    const basket = draft();
    const first = scrap({ purity: '22K' });
    basket.addItem(first);
    basket.addItem(scrap({ purity: '14K', label: 'Hurda Altın · 14 Ayar' }));

    expect(basket.items()[0]).toBe(first);
  });
});

/**
 * The card commission, which is the one figure at this counter that is said out loud to a customer
 * before it is ever written down. Both numbers are money the tenant either collects or does not.
 */
describe('cardSettlement', () => {
  const RATE = 2.5;

  it('leaves the charge alone and thins the takings when the tenant bears it', () => {
    // The customer is charged the face amount by definition — "mağaza öder" means the tenant absorbs
    // the bank's cut, not that it re-collects it.
    expect(cardSettlement(1000, RATE, 'Store')).toEqual({
      charged: 1000,
      netToStore: 975,
      commission: 25,
    });
  });

  it('names the bank cut itself, on either side of the bearer', () => {
    // The two figures above it imply the gap, and nobody subtracts under a customer's gaze — "why is
    // 12.242 not 12.467" is the question the box exists to answer, so it answers it.
    expect(cardSettlement(1000, RATE, 'Store')?.commission).toBe(25);

    // Larger when the customer bears it, and that is not a rounding artefact: the bank takes its cut
    // of the grossed-up charge, so the fee is a percentage of a bigger number.
    expect(cardSettlement(1000, RATE, 'Customer')?.commission).toBe(25.64);
  });

  it('grosses the charge up and keeps the takings whole when the customer bears it', () => {
    expect(cardSettlement(1000, RATE, 'Customer')).toEqual({
      charged: 1025.64,
      netToStore: 1000,
      commission: 25.64,
    });
  });

  /**
   * The reason the gross-up divides. This is the property that makes "müşteri öder" true: run the
   * charge back through the backend's own `NetOf` and the tenant must land on the line exactly.
   */
  it('is the exact inverse of the arithmetic the fiş will be written with', () => {
    for (const line of [1000, 4500, 137.4, 99_999.99]) {
      for (const rate of [0.5, 2.5, 9, 12.75]) {
        const settlement = cardSettlement(line, rate, 'Customer');

        // `NetOf(amount, card)` — Math.Round(amount * (1 - rate/100), 2, AwayFromZero).
        expect(round(settlement!.charged * (1 - rate / 100))).toBe(line);
      }
    }
  });

  it('does not add the rate, which would leave the tenant short every time', () => {
    // The rejected formula, pinned so nobody "simplifies" the division back into a multiplication:
    // the bank takes its cut of the *charged* figure, so 1.000 × 1,025 nets 999,38.
    const naive = round(1000 * (1 + RATE / 100));

    expect(naive).toBe(1025);
    expect(round(naive * (1 - RATE / 100))).toBe(999.38);
    expect(cardSettlement(1000, RATE, 'Customer')!.charged).not.toBe(naive);
  });

  it.each([
    ['no rate', null, 'Store'],
    ['a zero rate', 0, 'Store'],
    ['nobody bearing it', RATE, null],
  ] as const)('says nothing when there is %s', (_, rate, bearer) => {
    // Both figures would be the amount already on screen, and a row repeating it twice teaches the
    // reader to stop looking.
    expect(cardSettlement(1000, rate, bearer)).toBeNull();
  });

  it('refuses a customer-borne 100% rather than printing Infinity', () => {
    // No charge is large enough to leave the tenant the line, so there is no answer to give.
    expect(cardSettlement(1000, 100, 'Customer')).toBeNull();
  });

  it.each([100, 150])('says nothing for a tenant-borne rate of %s either', (rate) => {
    // A rate the form refuses stays in the box as it was typed, and the block under the box is
    // worked out from the box: a refused 150 drew "Mağazaya kalan −₺500,00" and a commission of
    // ₺1.500, for a card nobody can save. At the ceiling and over it there is no settlement to
    // show, whoever bears the cut.
    expect(cardSettlement(1000, rate, 'Store')).toBeNull();
  });

  it('still answers for a tenant-borne rate one hundredth under the ceiling', () => {
    // 99,99 — the largest rate either card screen takes.
    expect(cardSettlement(1000, 99.99, 'Store')).toEqual({
      charged: 1000,
      netToStore: 0.1,
      commission: 999.9,
    });
  });

  it('rounds both figures the way the backend does', () => {
    // 137,40 ÷ 0,975 = 140,9230…, and 137,40 × 0,975 = 133,965 — a boundary that goes away from zero.
    expect(cardSettlement(137.4, RATE, 'Customer')!.charged).toBe(140.92);
    expect(cardSettlement(137.4, RATE, 'Store')!.netToStore).toBe(133.97);
  });

  it('rounds a half kuruş up even where the double falls just under it', () => {
    // 137,40 × 0,975 happens to be exact in a double; 1.007 × 0,975 is 981.8249999999999. The
    // backend's CardSettlement holds 981,825 and writes 981,83 — so must the basket, or the till
    // seeds a Kalan of 25,18 the server reads as one kuruş short.
    expect(cardSettlement(1007, RATE, 'Store')).toEqual({
      charged: 1007,
      netToStore: 981.83,
      commission: 25.17,
    });
  });
});

describe('settlesAtABank', () => {
  it('asks a card where it lands, not only a transfer', () => {
    // Mirrors `TenderKindExtensions.SettlesAtABank`. A card slip settles into an account, and
    // without naming it the counter cannot read that terminal's commission sheet.
    expect(settlesAtABank('CreditCard')).toBe(true);
    expect(settlesAtABank('BankTransfer')).toBe(true);
  });

  it('gives every bank-settled tender a glyph of its own', () => {
    // The rule and the glyph are deliberately separate — they used to be one map, which made
    // `kind in RAIL_ICONS` a second derivation of the rule. This is what keeps them in step now: a
    // third rail tender added to the rule but given no icon falls through to its substance's and
    // reads as cash on the basket, next to the two that do not.
    for (const tender of Object.values(TenderKind)) {
      if (!settlesAtABank(tender)) continue;

      expect(tenderIcon(tender)).not.toBe(kindIcon(tenderValuableKind(tender)));
    }
  });
});

describe('monthlyInstalmentOf', () => {
  it('divides the charge, not the line', () => {
    // The customer's question at the counter. On a customer-borne card the terminal was given more
    // than the goods came to, and it is the charge the bank splits into months.
    expect(monthlyInstalmentOf(1025.64, 6)).toBe(170.94);
  });

  it('says nothing about a single charge', () => {
    // "1 × ₺1.000,00" is the total printed twice with a multiplication sign between them.
    expect(monthlyInstalmentOf(1000, 1)).toBeNull();
    expect(monthlyInstalmentOf(1000, null)).toBeNull();
  });

  it('rounds the way the rest of the basket does', () => {
    expect(monthlyInstalmentOf(1000, 3)).toBe(333.33);
    expect(monthlyInstalmentOf(1000, 7)).toBe(142.86);
  });
});

/**
 * What a card line settles of the fiş.
 *
 * <p><b>One rule, both bearers: the deposit.</b> The seller types the goods price either way; what the
 * bearer decides is what the terminal is given. Customer-borne it is given more, so the deposit lands
 * on the typed figure and the fiş closes. Store-borne it is given the typed figure, so the deposit is
 * short by the cut and the fiş stands open by it — which the counter takes in cash, because adding a
 * commission to what the cardholder is charged is what 5464/17 forbids.</p>
 *
 * <p>Pinned here because the counter has to agree with `SaleDocumentTender.Take` to the kuruş: the
 * basket total is the number under the seller's thumb all the way through, and a screen that
 * disagreed with the fiş it produced would be worse than one that showed nothing.</p>
 */
describe('what a card tender settles', () => {
  const card = (over: Partial<DraftTender> = {}): DraftTender => ({
    tenderKind: 'CreditCard',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: 1_000,
    basis: 'PerUnit',
    price: 1,
    card: { instalments: 1, commissionRate: 0, bearer: 'Store' },
    settlementVaultId: 7,
    bankAccountLabel: 'Garanti',
    labelPrice: null,
    description: null,
    label: 'Kart',
    ...over,
  });

  it('settles a store-borne card at the deposit, leaving the fiş short by the cut', () => {
    // ₺1.000 of goods, a ₺1.000 slip, ₺900 in the bank — the customer is a hundred lira short and the
    // document has to say so. Settled at the charge, the tenant had handed over a thousand lira of
    // goods against nine hundred in the bank and every figure read square.
    expect(
      tenderSettles(card({ card: { instalments: 1, commissionRate: 10, bearer: 'Store' } })),
    ).toBe(900);
  });

  it('settles a customer-borne card whole, because the terminal was given more', () => {
    expect(
      tenderSettles(card({ card: { instalments: 1, commissionRate: 10, bearer: 'Customer' } })),
    ).toBe(1_000);
  });

  it('leaves an uncommissioned tender alone', () => {
    expect(tenderSettles(card())).toBe(1_000);
    expect(
      tenderSettles(card({ card: { instalments: 1, commissionRate: 0, bearer: 'Store' } })),
    ).toBe(1_000);
  });

  it('leaves every other instrument alone — they arrive whole', () => {
    expect(tenderSettles(card({ tenderKind: 'Cash', card: null }))).toBe(1_000);
  });

  it('puts the fee where the bearer says, without touching the settled figure', () => {
    const settled = 1_000;

    // The tenant bears it: the terminal is given the goods price and the tenant banks less.
    const store = cardSettlement(settled, 10, 'Store')!;
    expect(store.charged).toBe(1_000);
    expect(store.netToStore).toBe(900);

    // The customer bears it: the terminal is given more so the tenant still banks the goods price.
    const customer = cardSettlement(settled, 10, 'Customer')!;
    expect(customer.charged).toBe(1_111.11);
    expect(customer.netToStore).toBe(1_000);
  });
});

/**
 * What a fiş may not be: a document that gives and takes the same thing.
 *
 * <p>₺1.000 out and ₺1.000 back leaves the drawer exactly where it started while the fiş and the
 * drawer's history each show two trades — a record nobody can read without working out that nothing
 * was exchanged. The server holds the same rule; this one only spares the seller a refusal after the
 * basket is built.</p>
 */
describe('SaleDraft givenAndTaken', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const gives = (kind: ValuableKind, currency: DisplayCurrency | null = null): DraftItem => ({
    productId: null,
    kind,
    currency,
    purity: kind === 'Gold' ? '22K' : null,
    goldCoinId: null,
    quantity: 1,
    basis: 'Lot',
    price: 1_000,
    labelPrice: 1_000,
    productKind: null,
    description: null,
    label: kind,
  });

  const takes = (tenderKind: TenderKind, currency: DisplayCurrency | null = null): DraftTender => ({
    tenderKind,
    currency,
    purity: tenderKind === 'Gold' ? '22K' : null,
    goldCoinId: null,
    quantity: 1,
    basis: 'Lot',
    price: 1_000,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: tenderKind,
  });

  /** ⭐ The wash: the same lira leaves and comes back, and the drawer never moved. */
  it('finds cash that is both given and taken, and refuses to complete', () => {
    const basket = draft();
    basket.vaultId.set(1);
    basket.addItem(gives('Cash', 'TRY'));
    basket.addTender(takes('Cash', 'TRY'));

    expect(basket.givenAndTaken()).toEqual([
      { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null },
    ]);
    expect(basket.canComplete()).toBe(false);
  });

  it('leaves an ordinary exchange alone — one thing given, another taken', () => {
    const basket = draft();
    basket.addItem(gives('Cash', 'TRY'));
    basket.addTender(takes('Gold'));

    expect(basket.givenAndTaken()).toEqual([]);
  });

  it('reads two currencies as two valuables', () => {
    const basket = draft();
    basket.addItem(gives('Cash', 'TRY'));
    basket.addTender(takes('Cash', 'USD'));

    expect(basket.givenAndTaken()).toEqual([]);
  });

  /**
   * A card settles at a bank rather than in the çekmece, but the tenant's bank money and its till money
   * are one holding — so cash out against a card in is the same wash as cash out against cash in, and
   * is refused as one.
   */
  it.each(['CreditCard', 'BankTransfer'] as const)(
    'catches a %s tender against cash paid out',
    (rail) => {
      const basket = draft();
      basket.addItem(gives('Cash', 'TRY'));
      basket.addTender(takes(rail, 'TRY'));

      expect(basket.givenAndTaken()).toEqual([
        { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null },
      ]);
    },
  );

  /**
   * The guard against over-correcting. Two ways of taking the same money sit on the same side of the
   * fiş and cannot pair with each other — a ring paid half in notes and half on a card is the
   * commonest split at a counter, and dropping the rail exemption must not touch it.
   */
  it('leaves a ring paid part in cash and part on a card alone', () => {
    const basket = draft();
    basket.addTender(takes('Cash', 'TRY'));
    basket.addTender(takes('CreditCard', 'TRY'));

    expect(basket.givenAndTaken()).toEqual([]);
  });

  it('names each colliding valuable once, however many rows carry it', () => {
    const basket = draft();
    basket.addItem(gives('Cash', 'TRY'));
    basket.addItem(gives('Cash', 'USD'));
    basket.addTender(takes('Cash', 'TRY'));
    basket.addTender(takes('Cash', 'USD'));

    expect(basket.givenAndTaken()).toHaveLength(2);
  });

  it('has nothing to find in an empty basket', () => {
    expect(draft().givenAndTaken()).toEqual([]);
  });
});

/**
 * What the refusal above is asking for, done by the counter instead of typed by it.
 *
 * <p>The commonest collision is change: ₺1.500 counted out against ₺1.000 taken back is one payment
 * of ₺500, and the seller was being told to work that out on paper. Netting is exact where the two
 * rows are the same substance at the same rate — no figure is invented, only two rows become one.</p>
 *
 * <p>Where it would have to invent one, the button is not offered and the refusal stands: a card slip
 * is a line on the bank's own statement, a lot price does not shrink with its quantity, and two rows
 * of the same money on one side leave no answer to which of them the netting comes off.</p>
 */
describe('SaleDraft netGivenAndTaken', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  /** Money in the fiş's own currency: the quantity *is* the money and the rate is 1. */
  const paysOut = (amount: number, basis: 'PerUnit' | 'Lot' = 'PerUnit'): DraftItem => ({
    productId: null,
    kind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: amount,
    basis,
    price: basis === 'Lot' ? amount : 1,
    labelPrice: null,
    productKind: null,
    description: null,
    label: 'Nakit',
  });

  const takesIn = (amount: number, tenderKind: TenderKind = 'Cash'): DraftTender => ({
    tenderKind,
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: amount,
    basis: 'PerUnit',
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'Nakit',
  });

  /** ⭐ Change: the counter handed over ₺500 and wrote it as ₺1.500 out and ₺1.000 back. */
  it('leaves the one line the counter actually handed over', () => {
    const basket = draft();
    basket.addItem(paysOut(1_500));
    basket.addTender(takesIn(1_000));

    expect(basket.canNet()).toBe(true);
    basket.netGivenAndTaken();

    expect(basket.items()).toHaveLength(1);
    expect(basket.items()[0].quantity).toBe(500);
    expect(basket.tenders()).toEqual([]);
    expect(basket.givenAndTaken()).toEqual([]);
  });

  /** The other direction: more came in than went out, so the takings row is what survives. */
  it('leaves the takings row when the money came in', () => {
    const basket = draft();
    basket.addItem(paysOut(1_000));
    basket.addTender(takesIn(1_500));

    basket.netGivenAndTaken();

    expect(basket.items()).toEqual([]);
    expect(basket.tenders()).toHaveLength(1);
    expect(basket.tenders()[0].quantity).toBe(500);
  });

  /** Nothing moved at all, so nothing is left to write. */
  it('drops both rows when the two sides are equal', () => {
    const basket = draft();
    basket.addItem(paysOut(5_000));
    basket.addTender(takesIn(5_000));

    basket.netGivenAndTaken();

    expect(basket.items()).toEqual([]);
    expect(basket.tenders()).toEqual([]);
  });

  /**
   * A card slip and a wire each have a counterpart the tenant does not own — a line on the bank's own
   * statement. `foldableTender` refuses to fold two of them into one for that reason, and a button
   * that made one disappear against cash would be the same lie told louder. Only the seller knows
   * whether a slip exists, so the refusal stands and they fix it themselves.
   */
  it.each<TenderKind>(['CreditCard', 'BankTransfer'])('leaves a %s slip alone', (rail) => {
    const basket = draft();
    basket.addItem(paysOut(1_500));
    basket.addTender(takesIn(1_000, rail));

    expect(basket.givenAndTaken()).toHaveLength(1);
    expect(basket.canNet()).toBe(false);
  });

  /** Two rows of the same money on one side leave no answer to which one shrinks. */
  it('refuses when one side carries the money twice', () => {
    const basket = draft();
    basket.addItem(paysOut(1_000));
    basket.addItem({ ...paysOut(500), description: 'ayrı' });
    basket.addTender(takesIn(1_200));

    expect(basket.items()).toHaveLength(2);
    expect(basket.canNet()).toBe(false);
  });

  /** A lot price is the line's total, not a rate — it does not shrink when the quantity does. */
  it('refuses when the row that would survive is priced as a lot', () => {
    const basket = draft();
    basket.addItem(paysOut(1_500, 'Lot'));
    basket.addTender(takesIn(1_000));

    expect(basket.canNet()).toBe(false);
  });

  /** The row that goes away entirely may be priced however it likes — nothing of it survives. */
  it('nets against a lot row that does not survive', () => {
    const basket = draft();
    basket.addItem(paysOut(1_000, 'Lot'));
    basket.addTender(takesIn(1_500));

    expect(basket.canNet()).toBe(true);
    basket.netGivenAndTaken();

    expect(basket.items()).toEqual([]);
    expect(basket.tenders()[0].quantity).toBe(500);
  });

  it('has nothing to net while nothing collides', () => {
    const basket = draft();
    basket.addItem(paysOut(1_000));

    expect(basket.canNet()).toBe(false);
  });

  /** A valuable sold at one rate and bought back at another, priced per unit on both rows. */
  const coinOut = (quantity: number, price: number): DraftItem => ({
    ...paysOut(0),
    kind: 'GoldCoin',
    currency: null,
    goldCoinId: 3,
    quantity,
    price,
    label: 'Yeni Çeyrek',
  });

  const coinIn = (quantity: number, price: number): DraftTender => ({
    ...takesIn(0, 'GoldCoin'),
    currency: null,
    goldCoinId: 3,
    quantity,
    price,
    label: 'Yeni Çeyrek',
  });

  /**
   * ⭐ The spread is the tenant's. Two çeyrek sold at 11.250 against one bought back at 10.900 leaves a
   * residual of 11.600; folded onto the sold row it would read 11.250, and the ₺350 would be gone with
   * nothing said. Only the quantity may change, so the refusal stands.
   */
  it('refuses a pair priced at two different rates', () => {
    const basket = draft();
    basket.addItem(coinOut(2, 11_250));
    basket.addTender(coinIn(1, 10_900));

    expect(basket.givenAndTaken()).toHaveLength(1);
    expect(basket.canNet()).toBe(false);

    basket.netGivenAndTaken();
    expect(basket.items()[0].quantity).toBe(2);
    expect(basket.tenders()).toHaveLength(1);
  });

  it('refuses foreign cash bought and sold at two kurs', () => {
    const basket = draft();
    basket.addItem({ ...paysOut(100), currency: 'USD', price: 41.5 });
    basket.addTender({ ...takesIn(500), currency: 'USD', price: 41 });

    expect(basket.givenAndTaken()).toHaveLength(1);
    expect(basket.canNet()).toBe(false);
  });

  it('nets a valuable given and taken at the one rate', () => {
    const basket = draft();
    basket.addItem(coinOut(2, 11_250));
    basket.addTender(coinIn(1, 11_250));

    expect(basket.canNet()).toBe(true);
    basket.netGivenAndTaken();

    expect(basket.items()).toEqual([expect.objectContaining({ quantity: 1, price: 11_250 })]);
    expect(basket.tenders()).toEqual([]);
  });
});

/**
 * The counter's mirror of `Sale.MixedKinds`: a basket is a gold, a silver or a fixed-cost fiş, and a
 * line of another kind is refused at the moment it is added rather than by the server at the end.
 * The residual follows the same kind — has altın on a gold fiş, has gümüş on a silver one, money on a
 * fixed-cost one — and is sent only while there is a residual at all.
 */
describe('SaleDraft kinds', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const piece = (
    productId: number,
    productKind: DraftItem['productKind'],
    price = 1_000,
  ): DraftItem => ({
    productId,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    labelPrice: price,
    productKind,
    description: null,
    label: `P-${productId}`,
  });

  const takes = (tenderKind: TenderKind, quantity = 1_000): DraftTender => ({
    tenderKind,
    currency: tenderKind === 'Cash' ? 'TRY' : null,
    purity: tenderKind === 'Gold' ? '14K' : tenderKind === 'SilverBar' ? '999' : null,
    goldCoinId: null,
    quantity,
    basis: 'Lot',
    price: quantity,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: tenderKind,
  });

  it('has no kind while it holds nothing but money, and takes any line then', () => {
    const basket = draft();
    basket.addTender(takes('Cash'));

    expect(basket.kind()).toBeNull();
    expect(basket.addItem(piece(1, 'Silver'))).toBe(true);
    expect(basket.kind()).toBe('Silver');
  });

  it('refuses a silver piece on a gold fiş, and leaves the basket as it was', () => {
    const basket = draft();
    basket.addItem(piece(1, 'Gold'));

    expect(basket.addItem(piece(2, 'Silver'))).toBe(false);
    expect(basket.items().map((line) => line.productId)).toEqual([1]);
  });

  it('refuses gold on a watch fiş, which takes money and nothing else', () => {
    const basket = draft();
    basket.addItem(piece(1, 'FixedCost'));

    expect(basket.addTender(takes('Gold'))).toBe(false);
    expect(basket.admits('Gold')).toBe(false);
    // Money settles a watch like anything else.
    expect(basket.addTender(takes('CreditCard'))).toBe(true);
  });

  it('reads a tender by what it is made of: a silver ingot makes a silver fiş', () => {
    const basket = draft();
    basket.addTender(takes('SilverBar'));

    expect(basket.kind()).toBe('Silver');
    expect(basket.addItem(piece(1, 'Gold'))).toBe(false);
  });

  it('frees the basket again once the only line of a kind is removed', () => {
    const basket = draft();
    basket.addItem(piece(1, 'Gold'));
    basket.removeItem(0);

    expect(basket.addItem(piece(2, 'FixedCost'))).toBe(true);
  });

  it('carries a gold fiş residual in has altın and a silver one in has gümüş', () => {
    const gold = draft();
    gold.addItem(piece(1, 'Gold'));
    gold.residualInMetal.set(true);

    const silver = draft();
    silver.addItem(piece(2, 'Silver'));
    silver.residualInMetal.set(true);

    expect(gold.currentAccountUnit()).toBe('PureGoldGram');
    expect(silver.currentAccountUnit()).toBe('PureSilverGram');
  });

  it('carries a fixed-cost fiş residual in money, whatever the toggle says', () => {
    const basket = draft();
    basket.addItem(piece(1, 'FixedCost'));
    basket.residualInMetal.set(true);

    expect(basket.residualMetal()).toBeNull();
    expect(basket.currentAccountUnit()).toBeNull();
  });

  it('sends no register once the fiş settles, even with the toggle left on', () => {
    const basket = draft();
    basket.addItem(piece(1, 'Gold', 1_000));
    basket.residualInMetal.set(true);
    basket.addTender(takes('Cash', 1_000));

    expect(basket.isSettled()).toBe(true);
    expect(basket.currentAccountUnit()).toBeNull();
  });

  it('forgets the toggle with the rest of the basket', () => {
    const basket = draft();
    basket.residualInMetal.set(true);
    basket.reset();

    expect(basket.residualInMetal()).toBe(false);
  });
});

/**
 * A barcoded piece the scanner read. The server prices it on the basket's lock and answers no price
 * when that lock holds no rate for what the piece is made of — a feed outage — so it reaches the
 * basket with no label at all. Such a piece used to go into the basket at ₺0,00: a line that could
 * be completed, with no floor on the server to stop it.
 */
describe('SaleDraft scanned pieces', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const ring = (
    productId = 7,
    productKind: ScannedPiece['productKind'] = 'Gold',
  ): ScannedPiece => ({
    productId,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    productKind,
    description: null,
    label: `YZK-0000${productId}`,
  });

  it('goes in at its label, which is its price until somebody argues it', () => {
    const basket = draft();

    expect(basket.enterPiece(ring(), 21_233.14)).toBe('entered');
    expect(basket.items()).toEqual([{ ...ring(), price: 21_233.14, labelPrice: 21_233.14 }]);
    expect(isAtLabel(basket.items()[0])).toBe(true);
  });

  it('asks for a price rather than adding a piece nothing priced at nothing', () => {
    const basket = draft();

    expect(basket.enterPiece(ring(), null)).toBe('needsPrice');
    expect(basket.items()).toEqual([]);
    expect(basket.isEmpty()).toBe(true);
  });

  it('refuses a piece of another fiş kind before asking for any price', () => {
    // A silver bracelet on a gold fiş does not belong there at any price: the seller is told that,
    // and is never asked to type one first.
    const basket = draft();
    basket.enterPiece(ring(7, 'Gold'), 21_233.14);

    expect(basket.enterPiece(ring(8, 'Silver'), null)).toBe('wrongKind');
    expect(basket.enterPiece(ring(8, 'Silver'), 950)).toBe('wrongKind');
    expect(basket.items().map((line) => line.productId)).toEqual([7]);
  });

  it('carries the price the seller typed, and no label, once it is priced by hand', () => {
    const basket = draft();
    const line = pricedByHand(ring(), 21_000);

    expect(line).toEqual({ ...ring(), price: 21_000, labelPrice: null });
    expect(basket.addItem(line)).toBe(true);
    // No label to stand at: a renewal reads the piece again, and never moves a price somebody typed.
    expect(isAtLabel(basket.items()[0])).toBe(false);
  });
});

/**
 * A valuable entered from the palette. A tile tapped again is the same line growing, not a second
 * row — and the line keeps the price it was agreed at, because the board may have moved since.
 */
describe('SaleDraft palette entries', () => {
  const draft = () => new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], noLock);

  const ceyrek = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 } as const;
  const gold22 = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null } as const;
  const silver = { kind: 'SilverBar', currency: null, purity: '999', goldCoinId: null } as const;
  const lira = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null } as const;

  const tap = (ref: ValuableRef) => ({ ref, quantity: 1, replace: false });
  const typed = (ref: ValuableRef, quantity: number) => ({ ref, quantity, replace: true });

  it('opens a new line at the price on the board', () => {
    const basket = draft();

    expect(basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek')).toBe('entered');
    expect(basket.items()).toEqual([
      expect.objectContaining({
        productId: null,
        ...ceyrek,
        quantity: 1,
        basis: 'PerUnit',
        price: 11_250,
        label: 'Yeni Çeyrek',
      }),
    ]);
  });

  it('grows the line on the next tap and keeps the price it was agreed at', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    // The board moved between the two taps; the çeyrek already on the fiş did not.
    basket.enterItem(tap(ceyrek), 11_400, 'Yeni Çeyrek');

    expect(basket.items()).toHaveLength(1);
    expect(basket.items()[0]).toMatchObject({ quantity: 2, price: 11_250 });
  });

  it('makes a weighed line exactly what was typed', () => {
    const basket = draft();
    basket.enterItem(typed(gold22, 3), 6_400, '22K Gram Altın');

    basket.enterItem(typed(gold22, 5), 6_400, '22K Gram Altın');

    expect(basket.items()).toHaveLength(1);
    expect(basket.items()[0].quantity).toBe(5);
  });

  it('passes over a lot, whose price is the whole line, and opens a line per piece', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.updateItem(0, { ...basket.items()[0], quantity: 3, basis: 'Lot', price: 33_000 });

    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    expect(basket.items().map((line) => [line.basis, line.quantity])).toEqual([
      ['Lot', 3],
      ['PerUnit', 1],
    ]);
  });

  it('asks for a price rather than adding a new line at nothing', () => {
    const basket = draft();

    expect(basket.enterItem(tap(ceyrek), null, 'Yeni Çeyrek')).toBe('needsPrice');
    expect(basket.items()).toEqual([]);
  });

  it('still grows a line it already has when the board has gone quiet', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    expect(basket.enterItem(tap(ceyrek), null, 'Yeni Çeyrek')).toBe('entered');
    expect(basket.items()[0].quantity).toBe(2);
  });

  it('refuses a valuable of another fiş kind before asking for any price', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    expect(basket.enterItem(typed(silver, 10), null, '999 Gümüş Külçe')).toBe('wrongKind');
    expect(basket.items()).toHaveLength(1);
  });

  it('takes counter cash as cash — never onto a card slip in the same money', () => {
    const basket = draft();
    basket.addTender({
      tenderKind: 'CreditCard',
      ...lira,
      quantity: 1_000,
      basis: 'PerUnit',
      price: 1,
      card: null,
      settlementVaultId: 4,
      bankAccountLabel: 'Garanti',
      labelPrice: null,
      description: null,
      label: 'TL',
    });

    basket.enterTender(typed(lira, 500), 1, 'TL');

    expect(basket.tenders().map((line) => [line.tenderKind, line.quantity])).toEqual([
      ['CreditCard', 1_000],
      ['Cash', 500],
    ]);
  });

  it('books a taken valuable under the tender of its own substance', () => {
    const basket = draft();

    basket.enterTender(typed(gold22, 10), 6_200, '22K Altın');

    expect(basket.tenders()[0]).toMatchObject({ tenderKind: 'Gold', ...gold22, price: 6_200 });
  });

  it('steps a counted line by one, and never below one', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    basket.stepItem(0, 1);
    expect(basket.items()[0].quantity).toBe(2);

    basket.stepItem(0, -1);
    basket.stepItem(0, -1);
    expect(basket.items()[0].quantity).toBe(1);
  });

  it('names the row a typed amount replaces — a lot beside it is not that row', () => {
    // 12,30 g of gold agreed as a lot of ₺20.000: a weight typed on the tile opens a new row, so the
    // box must start empty and be capped for a new row, not for the lot it will not touch.
    const basket = draft();
    basket.enterTender(typed(gold22, 12.3), 5_900, '22K Altın');
    basket.updateTender(0, { ...basket.tenders()[0], basis: 'Lot', price: 20_000 });

    expect(basket.tenderTally().quantityOf(gold22)).toBe(12.3);
    expect(basket.tenderEntryLines().quantityOf(gold22)).toBe(0);

    basket.enterTender(typed(gold22, 3.1), 5_900, '22K Altın');

    expect(basket.tenderEntryLines().quantityOf(gold22)).toBe(3.1);
  });

  it('names the plain row on the giving side the same way', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    expect(basket.itemEntryLines().quantityOf(ceyrek)).toBe(2);
    expect(basket.itemEntryLines().quantityOf(gold22)).toBe(0);
  });

  it('tallies each valuable across its rows, for the badges on the tray', () => {
    const basket = draft();
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.updateItem(0, { ...basket.items()[0], basis: 'Lot', price: 22_000 });
    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');

    expect(basket.itemTally().quantityOf(ceyrek)).toBe(3);
    expect(basket.itemTally().quantityOf(gold22)).toBe(0);
  });

  it('tallies taken cash without the card slips in the same money', () => {
    const basket = draft();
    basket.addTender({
      tenderKind: 'BankTransfer',
      ...lira,
      quantity: 2_000,
      basis: 'PerUnit',
      price: 1,
      card: null,
      settlementVaultId: 4,
      bankAccountLabel: 'Garanti',
      labelPrice: null,
      description: null,
      label: 'TL',
    });
    basket.enterTender(typed(lira, 500), 1, 'TL');

    expect(basket.tenderTally().quantityOf(lira)).toBe(500);
  });

  it('steps a taken line the same way', () => {
    const basket = draft();
    basket.enterTender(tap(ceyrek), 10_900, 'Yeni Çeyrek');

    basket.stepTender(0, 1);

    expect(basket.tenders()[0].quantity).toBe(2);
  });

  it('carries the board price as the label of a line it opens, on either side', () => {
    // What a renewal reads: a line still at this figure was never argued, and may move with the rate.
    const basket = draft();

    basket.enterItem(tap(ceyrek), 11_250, 'Yeni Çeyrek');
    basket.enterTender(typed(gold22, 10), 6_200, '22K Gram Altın');

    expect(basket.items()[0].labelPrice).toBe(11_250);
    expect(basket.tenders()[0].labelPrice).toBe(6_200);
  });

  it('gives money in the fiş’s own currency no label — its face is its price', () => {
    const basket = draft();

    basket.enterTender(typed(lira, 500), 1, 'TL');

    expect(basket.tenders()[0].labelPrice).toBeNull();
  });
});

/**
 * The basket's rate lock: one snapshot of the rates for everything priced into one fiş.
 *
 * <p>Prod fiş 2026-00001 was priced when the ring was scanned and sealed when "Tamamla" was tapped;
 * the rate had moved by 1,29 ₺ in between and a 0%-margin sale reported a loss. What is pinned here
 * is which lock a pricing action runs on, because that is the whole of the fix on this side.</p>
 */
describe('SaleDraft rate lock', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  /** The holder's own count: ten minutes, less its five-second margin. */
  const HELD_FOR_MS = 595_000;

  /** A server handing out lock-1, lock-2, … for ten minutes each. */
  const server = () => {
    let opened = 0;

    return vi.fn(async (): Promise<RateLockDto> => ({
      id: `lock-${++opened}`,
      expiresAt: '2026-10-03T09:10:00Z',
      lifetimeSeconds: 600,
    }));
  };

  /** A server whose asks are answered in turn: a lock, or a refusal. */
  const answering = (...answers: ('lock' | 'offline')[]) => {
    let opened = 0;

    return vi.fn(async (): Promise<RateLockDto> => {
      if (answers.shift() === 'offline') throw new Error('offline');

      return { id: `lock-${++opened}`, expiresAt: '2026-10-03T09:10:00Z', lifetimeSeconds: 600 };
    });
  };

  const draftOn = (open: () => Promise<RateLockDto>) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], open);

  const ring: DraftItem = {
    productId: 7,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price: 21_233.14,
    labelPrice: 21_233.14,
    productKind: 'Gold',
    description: null,
    label: 'YZK-00007',
  };

  /** ₺5.000 by wire: money in the fiş's own currency, which no rate prices. */
  const liraTransfer: DraftTender = {
    tenderKind: 'BankTransfer',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: 5_000,
    basis: 'PerUnit',
    price: 1,
    labelPrice: null,
    card: null,
    settlementVaultId: 12,
    bankAccountLabel: 'Garanti TL',
    description: null,
    label: 'TL',
  };

  it('opens a lock for the first pricing action of an empty basket', async () => {
    const basket = draftOn(server());

    expect(await basket.lockForPricing()).toBe('lock-1');
    expect(basket.rateLock.liveId()).toBe('lock-1');
  });

  it('opens a new one for every pricing action while the basket stays empty', async () => {
    // A dialog opened and closed again; minutes later a piece is scanned. Nothing was priced on the
    // first lock, so the next customer is not priced at a rate from minutes ago.
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();

    expect(await basket.lockForPricing()).toBe('lock-2');
    expect(open).toHaveBeenCalledTimes(2);
  });

  it('puts two pricing actions that overlap on one lock', async () => {
    const open = server();
    const basket = draftOn(open);

    const [first, second] = await Promise.all([basket.lockForPricing(), basket.lockForPricing()]);

    expect(first).toBe('lock-1');
    expect(second).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('keeps its lock once a line is in the basket', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    // The second piece, twenty seconds later: the same snapshot, whatever the market did since.
    expect(await basket.lockForPricing()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is stale once the lock lapses under a line, and prices nothing more on it', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(basket.rateStale()).toBe(true);
    // Not a new lock: the ring was priced on the old one, and only a renewal may re-read it.
    await expect(basket.lockForPricing()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is never stale while it is empty, and simply takes the next lock', async () => {
    const basket = draftOn(server());
    await basket.lockForPricing();

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(basket.rateStale()).toBe(false);
    expect(await basket.lockForPricing()).toBe('lock-2');
  });

  it('prices nothing on the lock an earlier action left behind when its next one will not open', async () => {
    // A tray opened and shut; minutes later the connection is down and a tray is opened again.
    // The interceptor has reported the open. Left holding the earlier lock, live, that tray's
    // tiles were priced on it — and so was the first line tapped from them.
    const open = answering('lock', 'offline', 'lock');
    const basket = draftOn(open);
    const abandoned = await basket.lockForPricing();

    await expect(basket.lockForPricing()).rejects.toThrow('offline');

    expect(basket.pricedOnHeldLock(abandoned)).toBe(false);
    expect(basket.rateLock.liveId()).toBeNull();
    expect(basket.rateLock.id()).toBeNull();
    // Nothing has run out and nothing is stale: the basket is empty, and holds no lock.
    expect(basket.rateLock.expired()).toBe(false);
    expect(basket.rateStale()).toBe(false);

    // The next pricing action tries again, and takes a lock of its own.
    expect(await basket.lockForPricing()).toBe('lock-2');
    expect(open).toHaveBeenCalledTimes(3);
  });

  it('still holds a lock that has run out while it is empty, though it is not stale', async () => {
    // Nothing in it to re-price, so the bar has nothing to say. A line dialog left open on it
    // through the lapse does: it reads the lock, not the basket, and says "Kur eskidi".
    const basket = draftOn(server());
    await basket.lockForPricing();

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(basket.rateStale()).toBe(false);
    expect(basket.rateLock.expired()).toBe(true);
    expect(basket.rateLock.liveId()).toBeNull();
  });

  it('is stale when the server refuses its lock, with every line where it was', async () => {
    // The server restarted and forgot the lock, or its ten minutes ran out while "Tamamla" was on
    // its way. The basket is the seller's work; none of it may be lost to that.
    const basket = draftOn(server());
    const id = await basket.lockForPricing();
    basket.addItem(ring);

    const refused = new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } });

    expect(recordLapse(basket.rateLock, id, refused)).toBe(true);
    expect(basket.rateStale()).toBe(true);
    expect(basket.items()).toEqual([ring]);
  });

  it("prices a scan that was in flight when the basket was reset on the new basket's lock", async () => {
    let landFirst!: (answer: RateLockDto) => void;
    let opened = 0;
    const open = vi.fn((): Promise<RateLockDto> => {
      opened++;
      if (opened === 1) return new Promise((resolve) => (landFirst = resolve));

      return Promise.resolve({
        id: 'second',
        expiresAt: '2026-10-03T09:10:00Z',
        lifetimeSeconds: 600,
      });
    });
    const basket = draftOn(open);

    const waiting = basket.lockForPricing();
    basket.reset();
    landFirst({ id: 'first', expiresAt: '2026-10-03T09:10:00Z', lifetimeSeconds: 600 });

    const id = await waiting;

    expect(id).toBe('second');
    expect(id).toBe(basket.rateLock.id());
  });

  it('forgets the lock with the rest of the basket', async () => {
    const basket = draftOn(server());
    await basket.lockForPricing();
    basket.addItem(ring);

    basket.reset();

    expect(basket.rateLock.id()).toBeNull();
    expect(basket.rateStale()).toBe(false);
  });

  it('takes a price read on the lock it holds', async () => {
    const basket = draftOn(server());

    const id = await basket.lockForPricing();

    expect(basket.pricedOnHeldLock(id)).toBe(true);
  });

  it('does not take a price read on a lock it has left', async () => {
    // The sale before it completed while the price was in flight: the basket was reset, and the
    // lock that price was read on is nobody's.
    const reset = draftOn(server());
    const released = await reset.lockForPricing();
    reset.reset();

    expect(reset.pricedOnHeldLock(released)).toBe(false);

    // Still empty, and another pricing action took a new lock: the first one's price is not this
    // basket's any more.
    const repriced = draftOn(server());
    const first = await repriced.lockForPricing();
    const second = await repriced.lockForPricing();

    expect(repriced.pricedOnHeldLock(first)).toBe(false);
    expect(repriced.pricedOnHeldLock(second)).toBe(true);
  });

  it('does not take a price while its lock is being replaced', async () => {
    let landSecond!: (answer: RateLockDto) => void;
    let opened = 0;
    const open = vi.fn((): Promise<RateLockDto> => {
      opened++;
      if (opened === 2) return new Promise((resolve) => (landSecond = resolve));

      return Promise.resolve({
        id: 'first',
        expiresAt: '2026-10-03T09:10:00Z',
        lifetimeSeconds: 600,
      });
    });
    const basket = draftOn(open);
    const first = await basket.lockForPricing();

    // Still good by its own clock — and already on its way out.
    const replacing = basket.lockForPricing();

    expect(basket.pricedOnHeldLock(first)).toBe(false);

    landSecond({ id: 'second', expiresAt: '2026-10-03T09:10:00Z', lifetimeSeconds: 600 });
    await replacing;
  });

  it('seals on the lock its prices were read on', async () => {
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);

    expect(await basket.lockForSealing()).toBe('lock-1');
    expect(open).toHaveBeenCalledTimes(1);
  });

  it('is not sealed on a fresh lock once its own has lapsed', async () => {
    // The fiş would carry the old prices at the new rate without the seller ever being asked.
    const open = server();
    const basket = draftOn(open);
    await basket.lockForPricing();
    basket.addItem(ring);
    vi.advanceTimersByTime(HELD_FOR_MS);

    await expect(basket.lockForSealing()).rejects.toBeInstanceOf(RateLockLapsed);
    expect(open).toHaveBeenCalledTimes(1);
    expect(basket.items()).toEqual([ring]);
  });

  /**
   * A basket with a line in it holds a lock that was taken for this basket. A first line that came
   * from a dialog on money at par took none — that dialog shows no price — so the basket takes a
   * new one as the line lands, whatever the holder was left holding. Left to "Tamamla" to open, the
   * gram figure read out came from a rate fetched when the screen was drawn and the fiş was sealed
   * at another.
   */
  describe('as it begins', () => {
    /** Lets an open that is going to land, land. */
    const settle = () => vi.advanceTimersByTimeAsync(0);

    /** ₺1.000 in notes: money at par, as a dialog or a tray's tile hands it over. */
    const liraCash: DraftTender = {
      ...liraTransfer,
      tenderKind: 'Cash',
      quantity: 1_000,
      settlementVaultId: null,
      bankAccountLabel: null,
    };

    const liraNote = { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null } as const;
    const ceyrek = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 } as const;

    /** A scanned ring before it has a price. */
    const scanned: ScannedPiece = {
      productId: 7,
      kind: null,
      currency: null,
      purity: null,
      goldCoinId: null,
      quantity: 1,
      basis: 'PerUnit',
      productKind: 'Gold',
      description: null,
      label: 'YZK-00007',
    };

    it('takes a new lock as a line from a dialog on money at par lands in it', async () => {
      // A fresh till, "Havale" saved as the first line.
      const open = server();
      const basket = draftOn(open);

      basket.addTender(liraTransfer);

      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.opening()).toBe(true);
      expect(basket.rateStale()).toBe(false);
      expect(basket.tenders()).toEqual([liraTransfer]);

      await settle();

      expect(basket.rateLock.liveId()).toBe('lock-1');
      expect(basket.rateStale()).toBe(false);
    });

    it('is not stale over a lapsed lock a pricing action left behind: that one goes as it begins', async () => {
      // A tray opened and shut ten minutes ago. Nothing in the basket was priced on its lock, and
      // "Kur eskidi" over a transfer in lira is a warning about a rate that is not in it.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();
      vi.advanceTimersByTime(HELD_FOR_MS);
      expect(basket.rateLock.expired()).toBe(true);

      basket.addTender(liraTransfer);

      expect(basket.rateStale()).toBe(false);
      expect(basket.rateLock.expired()).toBe(false);
      expect(open).toHaveBeenCalledTimes(2);

      await settle();

      expect(basket.rateLock.liveId()).toBe('lock-2');
      expect(basket.rateStale()).toBe(false);
    });

    it('does not adopt a live lock a pricing action left behind', async () => {
      // Still good by its clock and minutes old: the first priced line would be read on it, and it
      // would run out mid-sale.
      const open = server();
      const basket = draftOn(open);
      const abandoned = await basket.lockForPricing();

      basket.addTender(liraTransfer);

      expect(basket.pricedOnHeldLock(abandoned)).toBe(false);
      expect(basket.rateStale()).toBe(false);
      expect(open).toHaveBeenCalledTimes(2);

      await settle();

      expect(basket.rateLock.liveId()).toBe('lock-2');
    });

    it('takes none for a first line that was read on the lock it holds', async () => {
      // A scanned piece, a tray's tile, a quoted line whose price was then argued by hand: each
      // carries the lock's own figure as its label. That lock was taken to price it.
      const open = server();

      const piece = draftOn(open);
      await piece.lockForPricing();
      piece.enterPiece(scanned, 21_233.14);

      const tile = draftOn(open);
      await tile.lockForPricing();
      tile.enterItem({ ref: ceyrek, quantity: 1, replace: false }, 11_250, 'Yeni Çeyrek');

      const argued = draftOn(open);
      await argued.lockForPricing();
      argued.addItem({ ...ring, price: 21_000 });

      expect(open).toHaveBeenCalledTimes(3);
      expect(piece.rateLock.liveId()).toBe('lock-1');
      expect(tile.rateLock.liveId()).toBe('lock-2');
      expect(argued.rateLock.liveId()).toBe('lock-3');
    });

    it('takes none for a tile at par tapped in a tray: the tray took the basket’s lock as it opened', async () => {
      // "Nakit" opened on an empty basket and ₺1.000 typed on its lira tile. One lock in all.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();

      basket.enterTender({ ref: liraNote, quantity: 1_000, replace: true }, 1, 'TL');

      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.liveId()).toBe('lock-1');
    });

    it('shares the open a tray already has in flight when its tile at par is tapped first', async () => {
      const open = server();
      const basket = draftOn(open);

      const pricing = basket.lockForPricing();
      basket.enterTender({ ref: liraNote, quantity: 1_000, replace: true }, 1, 'TL');

      expect(await pricing).toBe('lock-1');
      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.liveId()).toBe('lock-1');
    });

    it('takes none for a price typed by hand in a dialog that had taken a lock', async () => {
      // A piece scanned in the feed's silence: the scan took the lock, the lock priced nothing, and
      // the seller typed the price. No label — and the lock it was asked on is still the basket's.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();

      basket.addItem(pricedByHand(scanned, 500));

      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.liveId()).toBe('lock-1');
    });

    it('takes a new one for a price typed by hand when the lock it was asked on is no longer live', async () => {
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();
      vi.advanceTimersByTime(HELD_FOR_MS);

      basket.addItem(pricedByHand(scanned, 500));

      expect(basket.rateStale()).toBe(false);
      expect(open).toHaveBeenCalledTimes(2);
    });

    it('leaves a labelled first line on the lock it was read on, lapsed or not', async () => {
      // Read a moment before the lock ran out. A new lock taken quietly would seal that figure on a
      // snapshot it was not read from; stale is the truth, and a renewal reads the line again.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();
      vi.advanceTimersByTime(HELD_FOR_MS);

      basket.addItem(ring);

      expect(basket.rateStale()).toBe(true);
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('takes none for a line that comes after the first, landed or still on its way', async () => {
      const open = server();
      const basket = draftOn(open);

      basket.addTender(liraTransfer);
      basket.addTender(liraCash);
      await settle();
      basket.addTender({ ...liraCash, quantity: 250 });

      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.liveId()).toBe('lock-1');
    });

    it('is sealed on that same lock when "Tamamla" is pressed before it has landed — one open in all', async () => {
      const open = server();
      const basket = draftOn(open);

      basket.addTender(liraTransfer);
      const sealing = basket.lockForSealing();

      expect(await sealing).toBe('lock-1');
      expect(await basket.lockForSealing()).toBe('lock-1');
      expect(await basket.lockForPricing()).toBe('lock-1');
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('needs its rate renewed when that lock will not open, and is priced and sealed on none until it is', async () => {
      // The interceptor has reported the open. The basket has its line and no lock: not one that
      // "Tamamla" may open and seal on unseen, and not one that can never be sealed — the renewal
      // the bar offers is the way through.
      const open = answering('offline', 'lock');
      const basket = draftOn(open);

      basket.addTender(liraTransfer);
      await settle();

      expect(basket.tenders()).toEqual([liraTransfer]);
      expect(basket.rateLock.id()).toBeNull();
      expect(basket.rateStale()).toBe(true);
      await expect(basket.lockForSealing()).rejects.toBeInstanceOf(RateLockLapsed);
      await expect(basket.lockForPricing()).rejects.toBeInstanceOf(RateLockLapsed);
      expect(open).toHaveBeenCalledTimes(1);

      // "Kuru yenile".
      const renewed = await basket.rateLock.renew();

      expect(basket.rateStale()).toBe(false);
      expect(await basket.lockForSealing()).toBe(renewed);
      expect(open).toHaveBeenCalledTimes(2);
    });

    it('does not fall back on the lock left behind when its own will not open', async () => {
      const open = answering('lock', 'offline');
      const basket = draftOn(open);
      const abandoned = await basket.lockForPricing();

      basket.addTender(liraTransfer);
      await settle();

      expect(basket.pricedOnHeldLock(abandoned)).toBe(false);
      expect(basket.rateStale()).toBe(true);
      await expect(basket.lockForSealing()).rejects.toBeInstanceOf(RateLockLapsed);
    });

    it('takes a new lock again when the line that began it is taken off and another begins it', async () => {
      const open = server();
      const basket = draftOn(open);
      basket.addTender(liraTransfer);
      await settle();

      basket.removeTender(0);
      basket.addTender(liraCash);
      await settle();

      expect(open).toHaveBeenCalledTimes(2);
      expect(basket.rateLock.liveId()).toBe('lock-2');
    });
  });

  /**
   * Whether the rate on screen is the rate a fiş of this basket would be sealed at. A basket takes
   * its lock a moment after its first line, a renewal moves it to another, and the read-out reads
   * its figure on the new lock one round trip later still. "Tamamla" tapped inside those two trips
   * sealed a has figure other than the one on screen, so it waits on this.
   */
  describe('the rate a fiş would be sealed at, against the one on screen', () => {
    /** Lets an open that is going to land, land. */
    const settle = () => vi.advanceTimersByTimeAsync(0);

    it('is not that rate while the basket’s lock is still on its way, whichever lock the read-out read', async () => {
      // A wire in lira as the first line, over a tray's lock: that one stays in sight until the
      // basket's own lands, and the figure on screen is still its.
      const basket = draftOn(server());
      const abandoned = await basket.lockForPricing();

      basket.addTender(liraTransfer);

      expect(basket.rateLock.id()).toBe(abandoned);
      expect(basket.sealsAtRateReadOn(abandoned)).toBe(false);
      expect(basket.sealsAtRateReadOn(null)).toBe(false);
    });

    it('is not that rate once the lock has landed either, until the read-out has read its figure on it', async () => {
      const basket = draftOn(server());
      basket.addTender(liraTransfer);
      await settle();
      expect(basket.rateLock.liveId()).toBe('lock-1');

      // Still the rate of the moment, read when the screen was drawn.
      expect(basket.sealsAtRateReadOn(null)).toBe(false);

      expect(basket.sealsAtRateReadOn('lock-1')).toBe(true);
    });

    it('is not that rate over a renewed lock until the read-out has moved to it', async () => {
      const basket = draftOn(server());
      await basket.lockForPricing();
      basket.addItem(ring);
      expect(basket.sealsAtRateReadOn('lock-1')).toBe(true);

      await basket.rateLock.renew();

      expect(basket.sealsAtRateReadOn('lock-1')).toBe(false);
      expect(basket.sealsAtRateReadOn('lock-2')).toBe(true);
    });

    it('is not that rate while the read-out has read nothing yet, whether or not the basket holds a lock', async () => {
      // "Nothing read yet" is not "read on no lock": a basket that holds none must not match it.
      const basket = draftOn(server());
      expect(basket.rateLock.id()).toBeNull();

      expect(basket.sealsAtRateReadOn(undefined)).toBe(false);

      await basket.lockForPricing();
      basket.addItem(ring);

      expect(basket.sealsAtRateReadOn(undefined)).toBe(false);
    });

    it('waits on nothing when the basket’s lock would not open: there is none coming, and the renewal is what stops the fiş', async () => {
      // It must not be able to stick. The basket holds no lock and the read-out is on none: what
      // keeps "Tamamla" away is the rate that has to be renewed, which the bar offers.
      const basket = draftOn(answering('offline'));
      basket.addTender(liraTransfer);
      await settle();

      expect(basket.sealsAtRateReadOn(null)).toBe(true);
      expect(basket.rateStale()).toBe(true);
    });
  });

  /**
   * Which lock, if any, an open line dialog is shown. Under lines it is the basket's own. Over an
   * empty basket it is only a lock that dialog asked for: handed whatever the holder happened to
   * hold, "Havale" turned to dollars found a tray's lock from minutes ago live, asked for none,
   * and its line began the basket on it.
   */
  describe('the lock a line dialog is shown', () => {
    /** Lets an open that is going to land, land. */
    const settle = () => vi.advanceTimersByTimeAsync(0);

    const dollars = { currency: 'USD' } as const;

    /** What the dialog is handed, as one value. */
    const shown = (basket: SaleDraft) => ({
      id: basket.lineLock.id(),
      opening: basket.lineLock.opening(),
      expired: basket.lineLock.expired(),
    });

    const NOTHING = { id: null, opening: false, expired: false };

    it('shows a dialog opened on the fiş’s own money nothing of a live lock left behind', async () => {
      // "Havale" over an empty basket that still holds the lock of a tray opened and shut.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();

      expect(await basket.lockForLine('Cash', null)).toBeNull();

      expect(open).toHaveBeenCalledTimes(1);
      expect(basket.rateLock.liveId()).toBe('lock-1');
      expect(shown(basket)).toEqual(NOTHING);
    });

    it('nor of a lapsed one: it has no price on a lock for "Kur eskidi" to be about', async () => {
      const basket = draftOn(server());
      await basket.lockForPricing();
      vi.advanceTimersByTime(HELD_FOR_MS);
      expect(basket.rateLock.expired()).toBe(true);

      await basket.lockForLine('Cash', null);

      expect(shown(basket)).toEqual(NOTHING);
    });

    it('takes a new lock when that dialog’s quote asks for one, and shows it that one', async () => {
      // Turned to dollars. Whatever is held was not taken for this line.
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();
      await basket.lockForLine('Cash', null);

      const asking = basket.lockForOpenLine();

      // On its way: a wait, with nothing of the old one in it.
      expect(shown(basket)).toEqual({ id: null, opening: true, expired: false });

      expect(await asking).toBe('lock-2');
      expect(shown(basket)).toEqual({ id: 'lock-2', opening: false, expired: false });
      expect(open).toHaveBeenCalledTimes(2);
    });

    it('takes a new lock as a dialog opens on something that needs a price, and shows it that one', async () => {
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();

      const opening = basket.lockForLine('Cash', dollars);

      expect(shown(basket)).toEqual({ id: null, opening: true, expired: false });

      expect(await opening).toBe('lock-2');
      expect(shown(basket)).toEqual({ id: 'lock-2', opening: false, expired: false });
      expect(open).toHaveBeenCalledTimes(2);
    });

    it('shows a dialog that has not asked nothing of an open another action has in flight, and shares it once it asks', async () => {
      // A tray opening as "Havale" is pressed. Told that a lock was on its way, the dialog turned
      // to dollars would wait for one it is never shown.
      const open = server();
      const basket = draftOn(open);
      const tray = basket.lockForPricing();
      await basket.lockForLine('Cash', null);

      expect(shown(basket)).toEqual(NOTHING);

      const asking = basket.lockForOpenLine();

      expect(shown(basket)).toEqual({ id: null, opening: true, expired: false });

      expect(await asking).toBe('lock-1');
      expect(await tray).toBe('lock-1');
      expect(shown(basket)).toEqual({ id: 'lock-1', opening: false, expired: false });
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('says a lock the dialog asked for has run out, over an empty basket as under lines', async () => {
      // Left open on a çeyrek for ten minutes with nothing in the basket: nothing is stale, and
      // the price on screen is still one whose lock has run out.
      const basket = draftOn(server());
      await basket.lockForLine('GoldCoin', null);

      vi.advanceTimersByTime(HELD_FOR_MS);

      expect(basket.rateStale()).toBe(false);
      expect(shown(basket)).toEqual({ id: null, opening: false, expired: true });
    });

    it('shows each dialog only what that dialog asked for: the one before it does not count', async () => {
      const open = server();
      const basket = draftOn(open);
      await basket.lockForLine('Cash', dollars);
      expect(shown(basket).id).toBe('lock-1');

      // Closed without a line, and "Havale" pressed.
      await basket.lockForLine('Cash', null);

      expect(shown(basket)).toEqual(NOTHING);
      expect(open).toHaveBeenCalledTimes(1);
    });

    /**
     * What a dialog asked for is its own for as long as it is open, and the basket forgets it by
     * itself: as the dialog closes, and as the basket is reset. Forgotten only by the next opening
     * starting over, the rule rested on every opener remembering to — and one that did not was
     * shown whatever the holder held, which is the door this block is about.
     */
    describe('once the dialog that asked is gone', () => {
      it.each([
        ['as it opened', (basket: SaleDraft) => basket.lockForLine('Cash', dollars)],
        [
          'when its quote wanted a price',
          async (basket: SaleDraft) => {
            await basket.lockForLine('Cash', null);

            return basket.lockForOpenLine();
          },
        ],
      ])(
        'shows nothing of the lock it asked for %s, to whatever opens next without asking',
        async (_, ask) => {
          const open = server();
          const basket = draftOn(open);
          await ask(basket);
          expect(shown(basket).id).toBe('lock-1');

          // Cancelled: no line came of it.
          basket.lineClosed();

          // Still the holder's, still live — and nobody's. Nothing has opened since to say so.
          expect(basket.rateLock.liveId()).toBe('lock-1');
          expect(shown(basket)).toEqual(NOTHING);
          expect(open).toHaveBeenCalledTimes(1);
        },
      );

      it('shows the next basket nothing of a lock taken since, once the one it asked over is reset', async () => {
        const basket = draftOn(server());
        await basket.lockForLine('Cash', dollars);

        basket.reset();
        // A tray opened on the new basket: a live lock, and no dialog has asked for it.
        await basket.lockForPricing();

        expect(basket.rateLock.liveId()).toBe('lock-2');
        expect(shown(basket)).toEqual(NOTHING);
      });

      it('goes on showing the basket’s own lock under lines, closed or not', async () => {
        // The rule is about an empty basket. Under lines there is nothing to forget.
        const basket = draftOn(server());
        await basket.lockForPricing();
        basket.addItem(ring);
        await basket.lockForLine('Cash', dollars);

        basket.lineClosed();

        expect(shown(basket)).toEqual({ id: 'lock-1', opening: false, expired: false });
      });

      it('asks afresh for a dialog that wants a price after one that asked was closed', async () => {
        const open = server();
        const basket = draftOn(open);
        await basket.lockForLine('Cash', dollars);
        basket.lineClosed();

        // An opener that told the basket nothing; its quote finds no lock and asks.
        expect(await basket.lockForOpenLine()).toBe('lock-2');
        expect(shown(basket)).toEqual({ id: 'lock-2', opening: false, expired: false });
        expect(open).toHaveBeenCalledTimes(2);
      });
    });

    it('shows the basket’s own lock under lines, asked for or not, and takes no other', async () => {
      const open = server();
      const basket = draftOn(open);
      await basket.lockForPricing();
      basket.addItem(ring);

      await basket.lockForLine('Cash', null);

      expect(shown(basket)).toEqual({ id: 'lock-1', opening: false, expired: false });
      expect(await basket.lockForOpenLine()).toBe('lock-1');
      expect(await basket.lockForLine('Cash', dollars)).toBe('lock-1');
      expect(open).toHaveBeenCalledTimes(1);
    });

    it('says the rate has run out under lines whose lock lapsed', async () => {
      const basket = draftOn(server());
      await basket.lockForPricing();
      basket.addItem(ring);
      await basket.lockForLine('Cash', null);

      vi.advanceTimersByTime(HELD_FOR_MS);

      expect(shown(basket)).toEqual({ id: null, opening: false, expired: true });
    });

    it('says so too under lines whose own lock would not open: the bar’s "Kur eskidi", and its renewal the way out', async () => {
      // The basket began on a wire in lira and its lock would not open. A dialog up at that moment
      // has no lock, none coming and none lapsed — and nothing it could ask would be given: the
      // rate has to be renewed first.
      const basket = draftOn(answering('offline'));
      basket.addTender(liraTransfer);
      await settle();
      expect(basket.rateStale()).toBe(true);

      expect(shown(basket)).toEqual({ id: null, opening: false, expired: true });
      await expect(basket.lockForOpenLine()).rejects.toBeInstanceOf(RateLockLapsed);
    });

    it('lands a price typed by hand on the lock its dialog took, never on the one left behind', async () => {
      // "Havale" over a tray's lock, turned to dollars, and nothing quotes dollars: the price is
      // typed and the line carries no label. The live lock it lands on is the dialog's own.
      const open = server();
      const basket = draftOn(open);
      const abandoned = await basket.lockForPricing();
      await basket.lockForLine('Cash', null);
      await basket.lockForOpenLine();

      basket.addTender({ ...liraTransfer, currency: 'USD', price: 40, labelPrice: null });
      await settle();

      expect(basket.pricedOnHeldLock(abandoned)).toBe(false);
      expect(basket.rateLock.liveId()).toBe('lock-2');
      expect(basket.rateStale()).toBe(false);
      expect(open).toHaveBeenCalledTimes(2);
    });

    /**
     * What a dialog's quote tells the basket, said to the lock it was handed. Each used to leave
     * the dialog as an output the screen carried here; what is pinned is that the lock's own two
     * ears do what those relays did.
     */
    describe('what the dialog’s quote tells it', () => {
      it('takes the lock a quote says it needs, as the ask of an open line does, and shows it', async () => {
        const open = server();
        const basket = draftOn(open);
        await basket.lockForPricing();
        await basket.lockForLine('Cash', null);

        basket.lineLock.need();

        // On its way in the very breath of the ask: the quote reads its wait off this.
        expect(shown(basket)).toEqual({ id: null, opening: true, expired: false });

        await settle();
        expect(shown(basket)).toEqual({ id: 'lock-2', opening: false, expired: false });
        expect(open).toHaveBeenCalledTimes(2);
      });

      it('says nothing back when that lock will not open: the failure is read off the lock, and nothing is thrown', async () => {
        // The interceptor has reported the open. A rejection left for nobody would fail this run.
        const open = answering('offline');
        const basket = draftOn(open);
        await basket.lockForLine('Cash', null);

        expect(() => basket.lineLock.need()).not.toThrow();
        await settle();

        // No lock, none on its way and none run out: what the quote calls a lock that failed.
        expect(shown(basket)).toEqual(NOTHING);
        expect(basket.rateLock.id()).toBeNull();
        expect(open).toHaveBeenCalledTimes(1);
      });

      it('nor when the rate has to be renewed first: the dialog says "Kur eskidi" itself, and no lock is taken', async () => {
        const open = server();
        const basket = draftOn(open);
        await basket.lockForPricing();
        basket.addItem(ring);
        vi.advanceTimersByTime(HELD_FOR_MS);

        expect(() => basket.lineLock.need()).not.toThrow();
        await settle();

        expect(shown(basket)).toEqual({ id: null, opening: false, expired: true });
        expect(open).toHaveBeenCalledTimes(1);
      });

      it('marks the basket’s lock lapsed when the server no longer knows it', async () => {
        const basket = draftOn(server());
        await basket.lockForPricing();
        basket.addItem(ring);

        basket.lineLock.refuse('lock-1');

        expect(basket.rateLock.expired()).toBe(true);
        expect(basket.rateStale()).toBe(true);
        expect(shown(basket)).toEqual({ id: null, opening: false, expired: true });
      });

      it('leaves the lock alone when the refusal names one the basket has left', async () => {
        // An answer that arrives late: the basket is on another lock by then.
        const basket = draftOn(server());
        await basket.lockForLine('Cash', dollars);
        basket.lineClosed();
        await basket.lockForLine('Cash', dollars);
        expect(shown(basket).id).toBe('lock-2');

        basket.lineLock.refuse('lock-1');

        expect(basket.rateLock.expired()).toBe(false);
        expect(shown(basket)).toEqual({ id: 'lock-2', opening: false, expired: false });
      });
    });
  });
});

/**
 * Whether what a line dialog opens on needs a price asked for it. Only that makes the opening a
 * pricing action: "Havale" on an empty basket used to open a new rate lock on every press, and the
 * lock re-read both price boards and the rate read-out, for a dialog that shows no price at all.
 */
describe('opensOnAQuote', () => {
  const lira = { currency: 'TRY' } as const;
  const dollar = { currency: 'USD' } as const;

  it('asks no price for a wire or a card, which open on the fiş’s own money', () => {
    // A new line nothing names: both rails are money, and the dialog seeds the fiş's currency.
    expect(opensOnAQuote(tenderValuableKind('BankTransfer'), null, 'TRY')).toBe(false);
    expect(opensOnAQuote(tenderValuableKind('CreditCard'), null, 'TRY')).toBe(false);
  });

  it('asks no price for a row of the fiş’s own money being corrected', () => {
    expect(opensOnAQuote('Cash', lira, 'TRY')).toBe(false);
  });

  it('asks one for money in another currency — a row corrected, or a tile nothing quoted', () => {
    expect(opensOnAQuote('Cash', dollar, 'TRY')).toBe(true);
  });

  it('reads “the fiş’s own” off the fiş, not off the lira', () => {
    // A dollar tenant: its dollars have no rate, and a lira note has one.
    expect(opensOnAQuote('Cash', dollar, 'USD')).toBe(false);
    expect(opensOnAQuote('Cash', lira, 'USD')).toBe(true);
    expect(opensOnAQuote('Cash', null, 'USD')).toBe(false);
  });

  it.each(['GoldCoin', 'Gold', 'SilverBar'] as const)(
    'always asks one for %s, which is never money',
    (kind) => {
      // Metal carries no currency of its own; a null there is not "the fiş's own".
      expect(opensOnAQuote(kind, { currency: null }, 'TRY')).toBe(true);
      expect(opensOnAQuote(kind, null, 'TRY')).toBe(true);
    },
  );
});

/**
 * Whether a line still stands at the tenant's own price — the one question a rate renewal asks of it.
 * At its label it may move to the new one; argued, it is left exactly where the counter put it.
 */
describe('isAtLabel', () => {
  const line = (over: Partial<Pick<DraftItem, 'basis' | 'price' | 'labelPrice'>>) => ({
    basis: 'PerUnit' as const,
    price: 11_250,
    labelPrice: 11_250 as number | null,
    ...over,
  });

  it('is at its label while the price is the tenant’s own', () => {
    expect(isAtLabel(line({}))).toBe(true);
  });

  it('is not once a kuruş has been argued off it', () => {
    expect(isAtLabel(line({ price: 11_249.99 }))).toBe(false);
  });

  it('is not when there is no label to stand at', () => {
    expect(isAtLabel(line({ labelPrice: null }))).toBe(false);
  });

  it('is never at its label as a lot — a lot price is a figure somebody agreed', () => {
    // The box means the whole line under `Lot`, so it could only match a unit price by accident.
    expect(isAtLabel(line({ basis: 'Lot' }))).toBe(false);
  });
});

/** What a rate renewal writes back: both baskets at once, with nothing else of the fiş disturbed. */
describe('SaleDraft reprice', () => {
  /** A server handing out lock-1, lock-2, … */
  const server = () => {
    let opened = 0;

    return vi.fn(async (): Promise<RateLockDto> => ({
      id: `lock-${++opened}`,
      expiresAt: '2026-10-03T09:10:00Z',
      lifetimeSeconds: 600,
    }));
  };

  const draft = (open: () => Promise<RateLockDto> = server()) =>
    new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], open);

  /** A basket holding a ring and its payment, on a live lock, and what a renewal would read of it. */
  const filled = async () => {
    const basket = draft();
    const lockId = await basket.lockForPricing();
    basket.addItem(ring(21_233.14, 21_233.14));
    basket.addTender(cash(21_233.14));
    const readFor = { items: basket.items(), tenders: basket.tenders() };

    return { basket, lockId, readFor };
  };

  const ring = (price: number, labelPrice: number): DraftItem => ({
    productId: 7,
    kind: null,
    currency: null,
    purity: null,
    goldCoinId: null,
    quantity: 1,
    basis: 'PerUnit',
    price,
    labelPrice,
    productKind: 'Gold',
    description: null,
    label: 'YZK-00007',
  });

  const cash = (amount: number): DraftTender => ({
    tenderKind: 'Cash',
    currency: 'TRY',
    purity: null,
    goldCoinId: null,
    quantity: amount,
    basis: 'PerUnit',
    price: 1,
    card: null,
    settlementVaultId: null,
    bankAccountLabel: null,
    labelPrice: null,
    description: null,
    label: 'TL',
  });

  const renewed = () => ({ items: [ring(21_240.02, 21_240.02)], tenders: [cash(21_233.14)] });

  it('installs a renewal read for the basket it holds, on the lock it holds', async () => {
    const { basket, lockId, readFor } = await filled();
    basket.notes.set('hediye paketi');

    expect(basket.reprice(renewed(), readFor, lockId)).toBe(true);

    expect(basket.items()[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
    expect(basket.currentAccountAmount()).toBe(6.88);
    // The rest of the fiş is not the rate's to touch.
    expect(basket.notes()).toBe('hediye paketi');
  });

  it('refuses a renewal read on a lock the basket has left', async () => {
    const { basket, lockId, readFor } = await filled();
    await basket.rateLock.renew();

    expect(basket.reprice(renewed(), readFor, lockId)).toBe(false);

    expect(basket.items()).toBe(readFor.items);
    expect(basket.tenders()).toBe(readFor.tenders);
  });

  it('refuses a renewal once the basket was reset and filled again', async () => {
    const { basket, lockId, readFor } = await filled();
    basket.reset();
    const newLock = await basket.lockForPricing();
    basket.addItem(ring(100, 100));
    const before = basket.items();

    expect(newLock).not.toBe(lockId);
    expect(basket.reprice(renewed(), readFor, lockId)).toBe(false);
    expect(basket.items()).toBe(before);
  });

  it('refuses a renewal once a line was added since the read', async () => {
    const { basket, lockId, readFor } = await filled();
    basket.addItem(ring(5_000, 5_000));

    expect(basket.reprice(renewed(), readFor, lockId)).toBe(false);

    expect(basket.items()).toHaveLength(2);
    expect(basket.items()[1]).toMatchObject({ price: 5_000 });
  });

  it('refuses a renewal once a line was removed since the read', async () => {
    const { basket, lockId, readFor } = await filled();
    basket.removeItem(0);

    expect(basket.reprice(renewed(), readFor, lockId)).toBe(false);

    expect(basket.items()).toHaveLength(0);
  });

  it('refuses a renewal while its lock is being replaced', async () => {
    const { basket, lockId, readFor } = await filled();
    void basket.rateLock.renew();

    expect(basket.rateLock.opening()).toBe(true);
    expect(basket.reprice(renewed(), readFor, lockId)).toBe(false);
    expect(basket.items()).toBe(readFor.items);
  });

  /** Çeyrek handed over the counter, `quantity` of them at `price` against `labelPrice`. */
  const coins = (quantity: number, price: number, labelPrice: number): DraftItem => ({
    productId: null,
    kind: 'GoldCoin',
    currency: null,
    purity: null,
    goldCoinId: 3,
    quantity,
    basis: 'PerUnit',
    price,
    labelPrice,
    productKind: null,
    description: null,
    label: 'Yeni Çeyrek',
  });

  /** Hurda taken in, `quantity` grams at `price` against `labelPrice`. */
  const scrap = (quantity: number, price: number, labelPrice: number): DraftTender => ({
    ...cash(quantity),
    tenderKind: 'Gold',
    currency: null,
    purity: '22K',
    price,
    labelPrice,
    label: '22K Hurda Altın',
  });

  /** A card slip for `amount`: money at a bank, which is never folded into another. */
  const slip = (amount: number): DraftTender => ({
    ...cash(amount),
    tenderKind: 'CreditCard',
    settlementVaultId: 9,
    bankAccountLabel: 'Garanti TL',
    label: 'Kart',
  });

  /** A basket of `items` and `tenders` on a live lock, and what a renewal would read of it. */
  const holding = async (items: DraftItem[], tenders: DraftTender[]) => {
    const basket = draft();
    const lockId = await basket.lockForPricing();
    items.forEach((line) => basket.addItem(line));
    tenders.forEach((line) => basket.addTender(line));

    return { basket, lockId, readFor: { items: basket.items(), tenders: basket.tenders() } };
  };

  it('folds two rows that a renewal made identical', async () => {
    // One çeyrek at the board's 11.250 and two the seller put at 11.300: two rows, because a price
    // is never blended. On the new lock the board itself says 11.300 — the first row moves there,
    // and now nothing but the quantity tells them apart.
    const { basket, lockId, readFor } = await holding(
      [coins(1, 11_250, 11_250), coins(2, 11_300, 11_250)],
      [],
    );
    expect(basket.items()).toHaveLength(2);

    const moved = { items: [coins(1, 11_300, 11_300), coins(2, 11_300, 11_300)], tenders: [] };

    expect(basket.reprice(moved, readFor, lockId)).toBe(true);
    expect(basket.items()).toEqual([coins(3, 11_300, 11_300)]);
  });

  it('installs the taken side too, folding what the drawer takes and never a card slip', async () => {
    const { basket, lockId, readFor } = await holding(
      [],
      [scrap(10, 5_900, 5_900), scrap(4, 5_905, 5_900), slip(1_000), slip(1_000)],
    );
    expect(basket.tenders()).toHaveLength(4);

    const moved = {
      items: [],
      tenders: [scrap(10, 5_905, 5_905), scrap(4, 5_905, 5_905), slip(1_000), slip(1_000)],
    };

    expect(basket.reprice(moved, readFor, lockId)).toBe(true);
    // The hurda is one row of fourteen grams at the new label; the two slips are still two lines
    // on the bank's statement.
    expect(basket.tenders()).toEqual([scrap(14, 5_905, 5_905), slip(1_000), slip(1_000)]);
    expect(basket.tendersTotal()).toBe(84_670);
  });

  it('takes a renewal read for an empty basket, and stays empty', async () => {
    // A lock opened by a tray or a dialog and then renewed with nothing in the basket: there is
    // nothing to move and nothing to refuse.
    const { basket, lockId, readFor } = await holding([], []);

    expect(basket.reprice({ items: [], tenders: [] }, readFor, lockId)).toBe(true);
    expect(basket.isEmpty()).toBe(true);
    expect(basket.rateStale()).toBe(false);
  });
});
