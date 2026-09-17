import type { LegDto, VaultTransactionDto } from '@core/api/models';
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

function leg(over: Partial<LegDto> = {}): LegDto {
  return {
    id: 'movement:1',
    kind: 'VaultMovement',
    direction: 'In',
    asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'Cash|TRY' },
    movementType: 'SaleTender',
    quantity: 2000,
    actorFullName: 'Omer Kocadere',
    description: null,
    isReversal: false,
    ...over,
  } as LegDto;
}

/** One transaction of one leg — what most of these tests need. */
function movement(
  over: Partial<VaultTransactionDto> = {},
  legOver: Partial<LegDto> = {},
): VaultTransactionDto {
  return {
    id: 'Manual:1',
    sourceKind: 'Manual',
    sourceId: null,
    number: 'M1',
    occurredAt: '2026-09-07T11:47:00Z',
    isCancelled: false,
    kind: null,
    profits: null,
    isProfitUncomputed: null,
    link: null,
    legs: [leg(legOver)],
    ...over,
  } as VaultTransactionDto;
}

describe('toDrawerRows', () => {
  it('signs the quantity so direction survives without colour', () => {
    const [incoming, outgoing] = toDrawerRows(
      [movement(), movement({ id: 'Manual:2' }, { direction: 'Out' })],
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
      [movement(), movement({ id: 'Manual:2' }, { direction: 'Out' })],
      context,
    );

    expect(incoming.quantityTone).toContain('success');
    expect(outgoing.quantityTone).toContain('error');
  });

  /**
   * Colour is spent on the one type that means something unusual happened. The ordinary ones stay
   * neutral, or the tag would put a second colour vocabulary against the amount's own green and red.
   */
  it('colours a cancellation, and nothing else', () => {
    const severity = (movementType: string) =>
      toDrawerRows([movement({}, { movementType } as never)], context)[0].causeSeverity;

    expect(severity('Reversal')).toBe('danger');
    expect(severity('SaleTender')).toBe('secondary');
    expect(severity('OpeningBalance')).toBe('secondary');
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
        movement({
          id: 'VaultTransfer:3',
          link: { target: 'VaultTransfer', id: 3, label: 'Depo' },
        }),
      ],
      context,
    );

    expect(sale.link?.route).toEqual(['/sales', 7]);
    expect(transfer.link?.route).toEqual(['/my-vault/transfers', 3]);
  });

  it('carries no link where there is no document to open', () => {
    const [row] = toDrawerRows([movement({}, { movementType: 'Deposit' })], context);

    expect(row.link).toBeNull();
  });

  it('lays out every leg of a transaction under its time and link', () => {
    const rows = toDrawerRows(
      [
        movement({
          id: 'SaleDocument:7',
          sourceKind: 'SaleDocument',
          sourceId: 7,
          number: '2026-00007',
          link: { target: 'SaleDocument', id: 7, label: '2026-00007' },
          legs: [
            leg({
              id: 'item:1',
              kind: 'Product',
              direction: 'Out',
              asset: null,
              movementType: null,
              quantity: 1,
              productName: 'Yüzük',
            }),
            leg({ id: 'tender:1', kind: 'Tender', movementType: null }),
          ],
        }),
      ],
      context,
    );

    expect(rows.map((r) => r.id)).toEqual(['SaleDocument:7/item:1', 'SaleDocument:7/tender:1']);
    expect(rows.map((r) => r.label)).toEqual(['Yüzük', 'Cash']);
    expect(rows.map((r) => r.cause)).toEqual([
      'vault.movementType.SaleItemOut',
      'vault.movementType.SaleTender',
    ]);
    expect(rows.every((r) => r.link?.route[1] === 7)).toBe(true);
  });

  /** Empty strings are the API's "nothing"; a row must not print an empty line for them. */
  it('reads a blank actor and description as absent', () => {
    const [row] = toDrawerRows([movement({}, { actorFullName: '', description: '' })], context);

    expect(row.actor).toBeNull();
    expect(row.description).toBeNull();
  });
});

describe('groupByDay', () => {
  const rowsOn = (...stamps: string[]) =>
    toDrawerRows(
      stamps.map((occurredAt, i) => movement({ id: `Manual:${i + 1}`, occurredAt })),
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
    // The server orders transactions and keeps each one's legs together; a group that sorted would
    // pull them apart.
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
