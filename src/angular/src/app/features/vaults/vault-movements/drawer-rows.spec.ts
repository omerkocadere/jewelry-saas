import type { VaultMovementDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { groupByDay, toDrawerRows, type DrawerRowContext } from './drawer-rows';

/**
 * The namer and the translator are the screen's, so they are stubbed to something legible rather
 * than mocked: what these tests are about is which rows carry which figures, not how a gram is
 * spelled.
 */
const context = {
  namer: {
    label: (asset: { kind: string }) => asset.kind,
    quantity: (_asset: unknown, quantity: number) => `${quantity}`,
  },
  t: (key: string) => key,
} as unknown as DrawerRowContext;

function movement(over: Partial<VaultMovementDto> = {}): VaultMovementDto {
  return {
    id: 1,
    asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'Cash|TRY' },
    quantity: 2000,
    movementType: 'SaleTender',
    occurredAt: '2026-09-07T11:47:00Z',
    actorFullName: 'Omer Kocadere',
    description: null,
    balanceAfter: null,
    link: null,
    costBasisPureGold: null,
    pureGoldValue: null,
    realizedProfitPureGold: null,
    ...over,
  } as VaultMovementDto;
}

describe('toDrawerRows', () => {
  it('signs the quantity so direction survives without colour', () => {
    const [incoming, outgoing] = toDrawerRows(
      [movement({ quantity: 2000 }), movement({ id: 2, quantity: -2000 })],
      context,
    );

    expect(incoming.quantity).toBe('+2000');
    // U+2212, not a hyphen — it lines up in a tabular-nums column.
    expect(outgoing.quantity).toBe('−2000');
  });

  /**
   * Money arriving in a drawer is good news and is drawn as such.
   *
   * <p>Written after `balanceToneClass` was reached for here by mistake and painted every incoming
   * ₺2.000 red — that one colours <i>debts</i>, where a positive number is money owed to the shop.
   * The two functions take the same argument and return the opposite answer, so nothing but a test
   * distinguishes them.</p>
   */
  it('draws value arriving as a gain, not as a debt', () => {
    const [incoming, outgoing] = toDrawerRows(
      [movement({ quantity: 2000 }), movement({ id: 2, quantity: -2000 })],
      context,
    );

    expect(incoming.quantityTone).toContain('success');
    expect(outgoing.quantityTone).toContain('error');
  });

  /**
   * The reason this file exists. A cash tender settled at the market rate values both sides the
   * same, and printing "0,286 / 0,286 / 0,000" under every such row was the noise that made the
   * screen unreadable.
   */
  it('drops the has figures when the gap between the two sides is nothing', () => {
    const [row] = toDrawerRows(
      [movement({ costBasisPureGold: 0.286, pureGoldValue: 0.286, realizedProfitPureGold: 0 })],
      context,
    );

    expect(row.ledger).toBeNull();
  });

  it('keeps them when the movement earned something', () => {
    const [row] = toDrawerRows(
      [movement({ costBasisPureGold: 1.482, pureGoldValue: 1.429, realizedProfitPureGold: -0.053 })],
      context,
    );

    expect(row.ledger).toEqual({
      cost: 1.482,
      value: 1.429,
      profit: -0.053,
      profitTone: expect.any(String),
    });
  });

  /** Half of the last displayed digit: nothing that would render as non-zero is ever suppressed. */
  it('keeps a gap that still prints at three decimals', () => {
    const [kept] = toDrawerRows(
      [movement({ costBasisPureGold: 1, pureGoldValue: 1.001, realizedProfitPureGold: 0.001 })],
      context,
    );
    const [dropped] = toDrawerRows(
      [movement({ costBasisPureGold: 1, pureGoldValue: 1, realizedProfitPureGold: 0.0004 })],
      context,
    );

    expect(kept.ledger).not.toBeNull();
    expect(dropped.ledger).toBeNull();
  });

  /**
   * Withheld by role, not by the screen: the server sends nulls to a reader who may not see cost.
   * A row missing one of the three cannot show any of them — two figures and a hole is a question.
   */
  it('shows nothing when the server withheld the figures', () => {
    const [row] = toDrawerRows(
      [movement({ costBasisPureGold: null, pureGoldValue: 0.286, realizedProfitPureGold: null })],
      context,
    );

    expect(row.ledger).toBeNull();
  });

  /**
   * The trap the link shape exists for: a collection's source is a ledger entry, but the thing to
   * open is the customer, and the server sends the customer's id.
   */
  it('opens the customer statement, never the ledger entry, for a collection', () => {
    const [row] = toDrawerRows(
      [movement({ link: { target: 'CustomerStatement', id: 5, label: 'Muhammet Bey' } })],
      context,
    );

    expect(row.link?.route).toEqual(['/customers', 5, 'statement']);
  });

  it('routes a fiş and a transfer to their own screens', () => {
    const [sale, transfer] = toDrawerRows(
      [
        movement({ link: { target: 'SaleDocument', id: 7, label: '2026-00007' } }),
        movement({ id: 2, link: { target: 'VaultTransfer', id: 3, label: 'Depo' } }),
      ],
      context,
    );

    expect(sale.link?.route).toEqual(['/sales', 7]);
    expect(transfer.link?.route).toEqual(['/my-vault/transfers', 3]);
  });

  it('carries no link where there is no document to open', () => {
    const [row] = toDrawerRows([movement({ movementType: 'CountAdjustment' })], context);

    expect(row.link).toBeNull();
  });

  /** Empty strings are the API's "nothing"; a row must not print an empty line for them. */
  it('reads a blank actor and description as absent', () => {
    const [row] = toDrawerRows([movement({ actorFullName: '', description: '' })], context);

    expect(row.actor).toBeNull();
    expect(row.description).toBeNull();
  });
});

describe('groupByDay', () => {
  const rowsOn = (...stamps: string[]) =>
    toDrawerRows(
      stamps.map((occurredAt, i) => movement({ id: i + 1, occurredAt })),
      context,
    );

  it('cuts a day where the date changes', () => {
    const days = groupByDay(
      rowsOn('2026-09-08T22:15:00Z', '2026-09-07T17:18:00Z', '2026-09-07T10:49:00Z'),
    );

    expect(days.map((d) => d.key)).toEqual(['2026-09-08', '2026-09-07']);
    expect(days.map((d) => d.rows.length)).toEqual([1, 2]);
  });

  it('keeps the order it was handed', () => {
    // The running balance is computed down the server's order, so a group that sorted would leave
    // every "Kalan" describing a sequence no longer on screen.
    const days = groupByDay(rowsOn('2026-09-07T10:49:00Z', '2026-09-07T17:18:00Z'));

    expect(days).toHaveLength(1);
    expect(days[0].rows.map((r) => r.occurredAt)).toEqual([
      '2026-09-07T10:49:00Z',
      '2026-09-07T17:18:00Z',
    ]);
  });

  it('reads the day off the timestamp rather than a local Date', () => {
    // 23:30 UTC is already the next day in Istanbul. Parsing would move this row under tomorrow's
    // heading; the server sent the day it meant.
    const days = groupByDay(rowsOn('2026-09-07T23:30:00Z'));

    expect(days[0].key).toBe('2026-09-07');
  });

  it('starts a new day for the same date a month later', () => {
    const days = groupByDay(rowsOn('2026-10-07T09:00:00Z', '2026-09-07T09:00:00Z'));

    expect(days.map((d) => d.key)).toEqual(['2026-10-07', '2026-09-07']);
  });

  it('returns nothing for an empty list', () => {
    expect(groupByDay([])).toEqual([]);
  });
});
