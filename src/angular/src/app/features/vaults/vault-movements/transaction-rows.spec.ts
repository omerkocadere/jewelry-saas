import type { LegDto, ValuableRefDto, VaultTransactionDto } from '@core/api/models';
import { valuableRefOf, type ValuableNamer } from '@shared/valuables/valuable';
import { describe, expect, it } from 'vitest';
import {
  groupByDay,
  toTransactionRows,
  type TransactionRow,
  type TransactionRowContext,
} from './transaction-rows';

/**
 * A drawer's history as blocks: one row per transaction, its legs as the fiş screen draws them, and
 * the profit the fiş stored — never one worked out here.
 *
 * <p>Figures are test fiş #1 of the profit model: a ring carrying 1,714 has sold for 2,60 gr of 14K
 * hurda (1,482) and ₺2.000 (0,286); it earned 0,054.</p>
 */

const DRAWER = 2;

/** Only `label` and `quantity` are asked of the namer; the rest of it needs an injector. */
const namer = {
  label: (asset: ValuableRefDto) =>
    asset.kind === 'Cash' ? 'Türk Lirası' : `${asset.purity} Altın`,
  quantity: (_asset: unknown, quantity: number) => `${quantity} gr`,
} as unknown as ValuableNamer;

const context: TransactionRowContext = {
  // en-US because only this locale's data is registered in the test environment.
  locale: 'en-US',
  namer,
  // The key back verbatim, so a test asserts on the key rather than on a translation.
  t: ((key: string) => key) as TransactionRowContext['t'],
};

const lira: ValuableRefDto = {
  kind: 'Cash',
  currency: 'TRY',
  purity: null,
  goldCoinId: null,
  assetKey: 'CASH:TRY',
};

const scrap14: ValuableRefDto = {
  kind: 'Gold',
  currency: null,
  purity: '14K',
  goldCoinId: null,
  assetKey: 'GOLD:14',
};

function leg(overrides: Partial<LegDto>): LegDto {
  return {
    id: 'item:1',
    kind: 'Product',
    direction: 'Out',
    asset: null,
    productCode: 'YZK-001',
    productName: 'Yüzük',
    tenderKind: null,
    movementType: null,
    quantity: 1,
    unitPrice: 12_000,
    amount: 12_000,
    amountUnit: 'TRY',
    fineValue: 1.714,
    costAmount: null,
    costCurrency: null,
    profit: null,
    standardAmount: null,
    rateUsed: null,
    card: null,
    vaultId: null,
    vaultName: null,
    actorFullName: 'Ayşe',
    description: null,
    ...overrides,
  };
}

const ring = leg({});

const scrapIn = leg({
  id: 'tender:1',
  kind: 'Tender',
  direction: 'In',
  asset: scrap14,
  productCode: null,
  productName: null,
  tenderKind: 'Gold',
  quantity: 2.6,
  unitPrice: 3_846.15,
  amount: 10_000,
  fineValue: 1.482,
  vaultId: DRAWER,
  vaultName: 'Vitrin',
});

const cashIn = leg({
  id: 'tender:2',
  kind: 'Tender',
  direction: 'In',
  asset: lira,
  productCode: null,
  productName: null,
  tenderKind: 'Cash',
  quantity: 2_000,
  unitPrice: 1,
  amount: 2_000,
  fineValue: 0.286,
  vaultId: DRAWER,
  vaultName: 'Vitrin',
});

/** Test fiş #1 as a drawer's history receives it. */
function fis(overrides: Partial<VaultTransactionDto> = {}): VaultTransactionDto {
  return {
    id: 418,
    vaultId: DRAWER,
    vaultName: 'Vitrin',
    sourceKind: 'SaleDocument',
    number: '2026-00001',
    occurredAt: '2026-09-07T11:47:00+00:00',
    isCancelled: false,
    kind: 'Gold',
    profits: [{ unit: 'PureGoldGram', amount: 0.054 }],
    isProfitUncomputed: false,
    link: { target: 'SaleDocument', id: 77, label: null },
    legs: [ring, scrapIn, cashIn],
    balancesAfter: [],
    ...overrides,
  };
}

/** A hand-typed or sourced drawer movement, as `MovementLegProjection` writes it. */
function movementLeg(overrides: Partial<LegDto>): LegDto {
  return leg({
    id: 'movement:1',
    kind: 'VaultMovement',
    direction: 'Out',
    asset: lira,
    productCode: null,
    productName: null,
    movementType: 'Expense',
    quantity: 5_000,
    unitPrice: null,
    amount: null,
    amountUnit: null,
    fineValue: null,
    vaultId: DRAWER,
    vaultName: 'Vitrin',
    actorFullName: 'Omer',
    ...overrides,
  });
}

function movement(overrides: Partial<VaultTransactionDto>): VaultTransactionDto {
  return {
    id: 9,
    vaultId: DRAWER,
    vaultName: 'Vitrin',
    sourceKind: 'Manual',
    number: 'M9',
    occurredAt: '2026-09-07T12:00:00+00:00',
    isCancelled: false,
    kind: null,
    profits: null,
    isProfitUncomputed: null,
    link: null,
    legs: [movementLeg({})],
    balancesAfter: [],
    ...overrides,
  };
}

describe('toTransactionRows', () => {
  it('draws a fiş as one block, its legs in the order the fiş reads', () => {
    const [row] = toTransactionRows([fis()], context);

    expect(row).toMatchObject({
      id: 418,
      number: '2026-00001',
      kindLabel: 'sale.kind.Gold',
      // The fiş's link label is its number; printing it twice says nothing.
      link: { route: ['/sales', 77], counterpart: null },
      isCancelled: false,
      actor: 'Ayşe',
      note: null,
    });
    expect(row.legs.map((l) => [l.code, l.place])).toEqual([
      ['productOut', 'legs.place.shelf'],
      ['goldIn', null],
      ['cashIn', null],
    ]);
  });

  it('prints the profit the fiş stored, never a difference of its legs', () => {
    // The legs say 1,768 − 1,714 = 0,054; the document says otherwise, and the document wins.
    const [row] = toTransactionRows(
      [fis({ profits: [{ unit: 'PureGoldGram', amount: 0.05 }] })],
      context,
    );

    expect(row.profit).toEqual({
      state: 'computed',
      profits: [{ unit: 'PureGoldGram', amount: 0.05 }],
    });
  });

  it('adds up Çıkan and Giren in the fiş own metal, under the profit they explain', () => {
    const [row] = toTransactionRows([fis()], context);

    expect(row.totals).toEqual({
      outgoing: '1.71 fineUnit.PureGoldGram',
      incoming: '1.77 fineUnit.PureGoldGram',
    });
    expect(row.legs.map((l) => l.fine)).toEqual([
      '1.71 fineUnit.PureGoldGram',
      '1.48 fineUnit.PureGoldGram',
      '0.29 fineUnit.PureGoldGram',
    ]);
  });

  it('says a profit was not worked out, and adds up no side that is missing a value', () => {
    const [row] = toTransactionRows(
      [
        fis({
          profits: [],
          isProfitUncomputed: true,
          legs: [ring, { ...scrapIn, fineValue: null }, cashIn],
        }),
      ],
      context,
    );

    expect(row.profit).toEqual({ state: 'uncomputed' });
    expect(row.totals).toBeNull();
  });

  it("shows a seller no profit, no has line and no placeholder — the server's payload has none", () => {
    const withheld = (l: LegDto): LegDto => ({ ...l, fineValue: null });
    const [row] = toTransactionRows(
      [
        fis({
          profits: [],
          isProfitUncomputed: null,
          legs: [withheld(ring), withheld(scrapIn), withheld(cashIn)],
        }),
      ],
      context,
    );

    expect(row.profit).toBeNull();
    expect(row.totals).toBeNull();
    expect(row.legs.every((l) => l.fine === null)).toBe(true);
  });

  it('prints no profit and no totals for a cancelled fiş, and keeps what moved', () => {
    // The document keeps the profit it stored; a cancelled fiş earned nothing, and the reports
    // count completed fişler only. The "İptal" tag says why.
    const [row] = toTransactionRows([fis({ isCancelled: true })], context);

    expect(row).toMatchObject({ isCancelled: true, profit: null, totals: null });
    expect(row.legs.map((l) => l.fine)).toEqual([
      '1.71 fineUnit.PureGoldGram',
      '1.48 fineUnit.PureGoldGram',
      '0.29 fineUnit.PureGoldGram',
    ]);
  });

  it('writes a silver fiş in has gümüş and a fixed-cost fiş in no metal at all', () => {
    const [silver, watch] = toTransactionRows(
      [
        fis({ kind: 'Silver', profits: [{ unit: 'PureSilverGram', amount: 45 }] }),
        fis({
          id: 419,
          kind: 'FixedCost',
          profits: [{ unit: 'EUR', amount: 100 }],
          legs: [{ ...ring, fineValue: null, costAmount: 100, costCurrency: 'EUR', profit: 100 }],
        }),
      ],
      context,
    );

    expect(silver.kindLabel).toBe('sale.kind.Silver');
    expect(silver.totals?.outgoing).toBe('1.71 fineUnit.PureSilverGram');
    expect(watch.kindLabel).toBe('sale.kind.FixedCost');
    expect(watch.totals).toBeNull();
    expect(watch.legs[0].fixedCost).toEqual({ currency: 'EUR', cost: 100, sale: 200, profit: 100 });
  });

  it('signs what crossed so direction survives without colour, and leaves the price unsigned', () => {
    const [row] = toTransactionRows([fis()], context);
    const [, hurda] = row.legs;

    expect(hurda).toMatchObject({
      signedQuantity: '+2.6 gr',
      quantityTone: 'text-accent-success',
    });
    expect(hurda.amount).not.toMatch(/^[+−-]/);
    // Lira on a lira fiş is at par: the amount already says how much, so nothing is signed.
    expect(row.legs[2].signedQuantity).toBeNull();
  });

  it('names a hand-typed row by why it was typed, and carries what was typed against it', () => {
    const [row] = toTransactionRows(
      [movement({ legs: [movementLeg({ description: 'Kira' })] })],
      context,
    );

    expect(row).toMatchObject({
      number: 'M9',
      kindLabel: 'vault.movementType.Expense',
      link: null,
      profit: null,
      totals: null,
      actor: 'Omer',
      note: 'Kira',
    });
    expect(row.legs[0]).toMatchObject({
      code: 'cashOut',
      amount: null,
      signedQuantity: '−5000 gr',
      quantityTone: 'text-accent-error',
      place: null,
    });
  });

  it('hands a hand-typed row its entry as typed, for "Düzelt" to open and "İptal et" to name', () => {
    const [row] = toTransactionRows(
      [
        movement({
          legs: [
            movementLeg({ description: 'Kira' }),
            movementLeg({ id: 'movement:2', asset: scrap14, quantity: 2.6, description: 'Kira' }),
          ],
        }),
      ],
      context,
    );

    expect(row.entry).toEqual({
      transactionId: 9,
      number: 'M9',
      movementType: 'Expense',
      lines: [
        { ref: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null }, quantity: 5_000 },
        {
          ref: { kind: 'Gold', currency: null, purity: '14K', goldCoinId: null },
          quantity: 2.6,
        },
      ],
      occurredAt: '2026-09-07T12:00:00+00:00',
      description: 'Kira',
    });
  });

  it('offers nothing to undo on a cancelled entry, a fiş, a transfer or a collection', () => {
    // A cancelled entry already has its undo; everything else is undone where it was made.
    const rows = toTransactionRows(
      [
        movement({
          isCancelled: true,
          legs: [
            movementLeg({}),
            movementLeg({ id: 'movement:2', direction: 'In', movementType: 'Reversal' }),
          ],
        }),
        fis(),
        movement({ id: 10, sourceKind: 'VaultTransfer', number: 'T4' }),
        movement({ id: 11, sourceKind: 'CurrentAccountEntry', number: 'C7' }),
      ],
      context,
    );

    expect(rows.map((row) => row.entry)).toEqual([null, null, null, null]);
  });

  it('opens a transfer at the transfer and names the drawer at the other end', () => {
    const [row] = toTransactionRows(
      [
        movement({
          sourceKind: 'VaultTransfer',
          number: 'T7',
          isCancelled: true,
          link: { target: 'VaultTransfer', id: 7, label: 'Depo' },
          legs: [
            movementLeg({ movementType: 'TransferOut', description: 'Sevk' }),
            movementLeg({
              id: 'movement:2',
              direction: 'In',
              movementType: 'Reversal',
              description: 'Sevk',
            }),
          ],
        }),
      ],
      context,
    );

    expect(row).toMatchObject({
      kindLabel: 'vaultMovements.kind.VaultTransfer',
      link: { route: ['/my-vault/transfers'], queryParams: { detail: 7 }, counterpart: 'Depo' },
      isCancelled: true,
      // The same note on both legs is one note.
      note: 'Sevk',
    });
    expect(row.legs.map((l) => l.signedQuantity)).toEqual(['−5000 gr', '+5000 gr']);
  });

  it('opens a cari entry at the customer, not at the ledger entry', () => {
    const [row] = toTransactionRows(
      [
        movement({
          sourceKind: 'CurrentAccountEntry',
          number: 'C31',
          link: { target: 'CounterpartyStatement', id: 5, label: 'Ahmet Yılmaz' },
          legs: [movementLeg({ direction: 'In', movementType: 'Deposit' })],
        }),
      ],
      context,
    );

    expect(row).toMatchObject({
      kindLabel: 'vaultMovements.kind.CurrentAccountEntry',
      link: { route: ['/counterparties', 5, 'statement'], counterpart: 'Ahmet Yılmaz' },
    });
  });

  it('names a count by what wrote it, since a count has no screen to open', () => {
    const [, count] = toTransactionRows(
      [movement({}), movement({ id: 10, sourceKind: 'VaultCount', number: 'S4' })],
      context,
    );

    expect(count).toMatchObject({ kindLabel: 'vaultMovements.kind.VaultCount', link: null });
  });

  it('draws a transaction once, and hands back the same row for it on every later page', () => {
    // A phone's history grows a page at a time; "load more" must not redraw the pages before it.
    const drawn = new WeakMap<VaultTransactionDto, TransactionRow>();
    const first = fis();
    const [once] = toTransactionRows([first], context, drawn);
    const [again, next] = toTransactionRows([first, fis({ id: 419 })], context, drawn);

    expect(again).toBe(once);
    expect(next.id).toBe(419);
  });
});

describe('the balance after a leg', () => {
  it("is what the drawer held of the leg's valuable, written in its own unit", () => {
    const [row] = toTransactionRows(
      [movement({ balancesAfter: [{ asset: lira, quantity: 660_000, legId: 'movement:1' }] })],
      context,
    );

    expect(row.legs[0].balanceAfter).toBe(
      context.namer.quantity(valuableRefOf(lira.kind, lira), 660_000),
    );
  });

  it('is nothing for a leg that never touched this drawer', () => {
    const elsewhere = movementLeg({ vaultId: 99, vaultName: 'Depo' });
    const [row] = toTransactionRows(
      [
        movement({
          legs: [elsewhere],
          balancesAfter: [{ asset: lira, quantity: 660_000, legId: 'movement:1' }],
        }),
      ],
      context,
    );

    expect(row.legs[0].balanceAfter).toBeNull();
  });

  it('reads a movement block line by line: the debit and then the return are two figures', () => {
    const two = [
      movementLeg({ id: 'movement:1', direction: 'Out', quantity: 1 }),
      movementLeg({ id: 'movement:2', direction: 'In', quantity: 1 }),
    ];
    const [row] = toTransactionRows(
      [
        movement({
          legs: two,
          balancesAfter: [
            { asset: lira, quantity: 600_000, legId: 'movement:1' },
            { asset: lira, quantity: 600_001, legId: 'movement:2' },
          ],
        }),
      ],
      context,
    );
    const lira600 = context.namer.quantity(valuableRefOf(lira.kind, lira), 600_000);
    const lira601 = context.namer.quantity(valuableRefOf(lira.kind, lira), 600_001);

    expect(row.legs.map((l) => l.balanceAfter)).toEqual([lira600, lira601]);
  });

  it('is shared by two legs of one valuable on a fiş, which has no movement to be matched to', () => {
    const [row] = toTransactionRows(
      [
        fis({
          legs: [cashIn, cashIn],
          balancesAfter: [{ asset: lira, quantity: 1_000, legId: null }],
        }),
      ],
      context,
    );

    expect(row.legs[0].balanceAfter).not.toBeNull();
    expect(row.legs[0].balanceAfter).toBe(row.legs[1].balanceAfter);
  });

  it('is nothing where the server counted none', () => {
    const [row] = toTransactionRows([movement({ balancesAfter: [] })], context);

    expect(row.legs[0].balanceAfter).toBeNull();
  });
});

describe('a history of several drawers', () => {
  // The same transfer, as the two drawers' ledgers each read it: out of Vitrin (2), into Kasa (5).
  const outOf = movement({
    id: 21,
    vaultId: 2,
    vaultName: 'Vitrin',
    number: 'T9',
    legs: [
      movementLeg({
        id: 'movement:1',
        direction: 'Out',
        quantity: 100,
        vaultId: 2,
        vaultName: 'Vitrin',
      }),
    ],
    balancesAfter: [{ asset: lira, quantity: 900, legId: 'movement:1' }],
  });
  const into = movement({
    id: 22,
    vaultId: 5,
    vaultName: 'Kasa',
    number: 'T9',
    legs: [
      movementLeg({
        id: 'movement:2',
        direction: 'In',
        quantity: 100,
        vaultId: 5,
        vaultName: 'Kasa',
      }),
    ],
    balancesAfter: [{ asset: lira, quantity: 600, legId: 'movement:2' }],
  });

  it('says which drawer each block is of', () => {
    const [first, second] = toTransactionRows([outOf, into], context);

    expect([first.vaultId, first.vaultName]).toEqual([2, 'Vitrin']);
    expect([second.vaultId, second.vaultName]).toEqual([5, 'Kasa']);
    // One transfer, two blocks, one number.
    expect([first.number, second.number]).toEqual(['T9', 'T9']);
  });

  it("reads each block's legs against that block's own drawer, never the page's", () => {
    // The leg of the Kasa block is on Kasa: "here" for it, though it is another drawer than the first
    // block's. With one drawer for the whole page it would read as a leg elsewhere and lose its balance.
    const [first, second] = toTransactionRows([outOf, into], context);

    expect(first.legs[0].place).toBeNull();
    expect(second.legs[0].place).toBeNull();
    expect(first.legs[0].balanceAfter).toBe(
      context.namer.quantity(valuableRefOf(lira.kind, lira), 900),
    );
    expect(second.legs[0].balanceAfter).toBe(
      context.namer.quantity(valuableRefOf(lira.kind, lira), 600),
    );
  });

  it('still names a leg that is on another drawer than its own block as a place', () => {
    const [row] = toTransactionRows(
      [
        movement({
          vaultId: 5,
          vaultName: 'Kasa',
          legs: [movementLeg({ vaultId: 2, vaultName: 'Vitrin' })],
          balancesAfter: [{ asset: lira, quantity: 1, legId: 'movement:1' }],
        }),
      ],
      context,
    );

    expect(row.legs[0].place).not.toBeNull();
    expect(row.legs[0].balanceAfter).toBeNull();
  });
});

describe('groupByDay', () => {
  /** A reader in Istanbul, pinned so the expected days do not depend on the machine's zone. */
  const ISTANBUL = '+0300';

  const at = (id: number, occurredAt: string) =>
    toTransactionRows([movement({ id, occurredAt })], { ...context, timeZone: ISTANBUL })[0];

  const ids = (days: ReturnType<typeof groupByDay>) => days.map((d) => d.rows.map((r) => r.id));

  it('cuts where the day changes and keeps the order it was given, newest first or oldest first', () => {
    // Midday in Istanbul, well clear of midnight either way.
    const newest = [
      at(3, '2026-09-08T09:00:00+00:00'),
      at(2, '2026-09-07T15:00:00+00:00'),
      at(1, '2026-09-07T09:00:00+00:00'),
    ];

    expect(ids(groupByDay(newest))).toEqual([[3], [2, 1]]);
    expect(ids(groupByDay([...newest].reverse()))).toEqual([[1, 2], [3]]);
  });

  it("files a transaction under the reader's own calendar day, not the UTC one", () => {
    // The server writes UTC. 22:30 UTC on the 7th is 01:30 on the 8th in Istanbul: the same shop
    // morning as the 08:00 sale, and a different day from the 23:00 one the evening before.
    const days = groupByDay([
      at(1, '2026-09-07T20:00:00+00:00'),
      at(2, '2026-09-07T22:30:00+00:00'),
      at(3, '2026-09-08T05:00:00+00:00'),
    ]);

    expect(days.map((d) => d.key)).toEqual(['2026-09-07', '2026-09-08']);
    expect(ids(days)).toEqual([[1], [2, 3]]);
  });
});
