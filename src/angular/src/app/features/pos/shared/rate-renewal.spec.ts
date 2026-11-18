import type { ValuableRef } from '@shared/valuables/valuable';
import { describe, expect, it, vi } from 'vitest';
import {
  LineNotRepriced,
  readTenantPrices,
  renewalOf,
  type TenantPriceReader,
} from './rate-renewal';
import { isAtLabel, type DraftItem, type DraftTender } from './sale-draft';

const ceyrek: ValuableRef = { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 3 };
const scrap22: ValuableRef = { kind: 'Gold', currency: null, purity: '22K', goldCoinId: null };

/** A barcoded piece: at its label unless a price was argued. */
const piece = (productId: number, labelPrice: number, price = labelPrice): DraftItem => ({
  productId,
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
  label: `P-${productId}`,
});

/** Çeyrek handed over the counter. */
const coins = (
  quantity: number,
  labelPrice: number | null,
  price = labelPrice ?? 0,
): DraftItem => ({
  productId: null,
  ...ceyrek,
  quantity,
  basis: 'PerUnit',
  price,
  labelPrice,
  productKind: null,
  description: null,
  label: 'Yeni Çeyrek',
});

/** Hurda taken in. */
const scrap = (quantity: number, labelPrice: number, price = labelPrice): DraftTender => ({
  tenderKind: 'Gold',
  currency: null,
  purity: '22K',
  goldCoinId: null,
  quantity,
  basis: 'PerUnit',
  price,
  labelPrice,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: '22K Hurda Altın',
});

/** Lira taken on a lira fiş: no rate, no label, nothing to read. */
const cash = (amount: number): DraftTender => ({
  tenderKind: 'Cash',
  currency: 'TRY',
  purity: null,
  goldCoinId: null,
  quantity: amount,
  basis: 'PerUnit',
  price: 1,
  labelPrice: null,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: 'TL',
});

describe('readTenantPrices', () => {
  it('asks every line on the new lock — a piece by its id, a valuable by what it is and which way it moves', async () => {
    const reader: TenantPriceReader = {
      product: vi.fn(async () => 21_240.02),
      valuable: vi.fn(async (_ref, side) => (side === 'Sell' ? 11_300 : 5_905)),
    };

    const prices = await readTenantPrices(
      { items: [piece(7, 21_233.14), coins(2, 11_250)], tenders: [scrap(10, 5_900), cash(500)] },
      'TRY',
      'lock-2',
      reader,
    );

    expect(prices).toEqual({ items: [21_240.02, 11_300], tenders: [5_905, null] });
    expect(reader.product).toHaveBeenCalledWith(7, 'lock-2');
    expect(reader.valuable).toHaveBeenCalledWith(ceyrek, 'Sell', 'lock-2');
    expect(reader.valuable).toHaveBeenCalledWith(scrap22, 'Buy', 'lock-2');
    // Money in the fiş's own currency has no price to read: its face is its price.
    expect(reader.valuable).toHaveBeenCalledTimes(2);
  });

  it('reads a line that never had a label too', async () => {
    // Added while nothing quoted it. A new lock may quote it, and then it has a label again.
    const reader: TenantPriceReader = {
      product: vi.fn(),
      valuable: vi.fn(async () => 11_300),
    };

    const prices = await readTenantPrices(
      { items: [coins(1, null, 11_000)], tenders: [] },
      'TRY',
      'lock-2',
      reader,
    );

    expect(prices.items).toEqual([11_300]);
  });

  it('reads a piece nothing can price on the new lock as having no price', async () => {
    // The lock holds no rate for the piece's metal. That is "nothing quotes this line" — the answer
    // a valuable gives in the same silence — and never a price of nothing.
    const reader: TenantPriceReader = {
      product: vi.fn(async () => null),
      valuable: vi.fn(),
    };

    const prices = await readTenantPrices(
      { items: [piece(7, 21_233.14)], tenders: [] },
      'TRY',
      'lock-2',
      reader,
    );

    expect(prices.items).toEqual([null]);
  });

  it('gives the whole renewal up when one line cannot be read, and names that line', async () => {
    const lost = piece(8, 9_000);
    const reader: TenantPriceReader = {
      product: vi.fn(async (productId: number) => {
        if (productId === 8) throw new Error('gone');

        return 21_240.02;
      }),
      valuable: vi.fn(),
    };

    const reading = readTenantPrices(
      { items: [piece(7, 21_233.14), lost], tenders: [] },
      'TRY',
      'lock-2',
      reader,
    );

    // Half a basket re-priced is "eski fiyat kalsın" chosen for the seller, on the lines that failed.
    await expect(reading).rejects.toBeInstanceOf(LineNotRepriced);
    await expect(reading).rejects.toMatchObject({ line: lost });
  });

  describe('one question, asked once', () => {
    /** A lot of çeyrek at an agreed figure: its own row beside the one priced per piece. */
    const lot = (quantity: number, agreed: number): DraftItem => ({
      ...coins(quantity, 11_250, agreed),
      basis: 'Lot',
    });

    it('asks once for two rows of one valuable on one side, and hands both the one answer', async () => {
      // On a lock every answer to one question is the same figure: four hurda rows were four
      // requests for it.
      const reader: TenantPriceReader = {
        product: vi.fn(),
        valuable: vi.fn(async (_ref, side) => (side === 'Sell' ? 11_300 : 5_905)),
      };

      const prices = await readTenantPrices(
        {
          items: [coins(2, 11_250), lot(5, 55_000)],
          tenders: [scrap(10, 5_900), scrap(4, 5_900, 5_800), scrap(1, 5_900, 5_750)],
        },
        'TRY',
        'lock-2',
        reader,
      );

      expect(prices).toEqual({ items: [11_300, 11_300], tenders: [5_905, 5_905, 5_905] });
      expect(reader.valuable).toHaveBeenCalledTimes(2);
      expect(reader.valuable).toHaveBeenCalledWith(ceyrek, 'Sell', 'lock-2');
      expect(reader.valuable).toHaveBeenCalledWith(scrap22, 'Buy', 'lock-2');
    });

    it('asks what the tenant sells a thing for and what it pays for it as two questions', async () => {
      // The same çeyrek on both sides of the counter: the board has a price for each.
      const taken: DraftTender = {
        ...scrap(1, 11_100),
        tenderKind: 'GoldCoin',
        purity: null,
        goldCoinId: ceyrek.goldCoinId,
        label: 'Yeni Çeyrek',
      };
      const reader: TenantPriceReader = {
        product: vi.fn(),
        valuable: vi.fn(async (_ref, side) => (side === 'Sell' ? 11_300 : 11_150)),
      };

      const prices = await readTenantPrices(
        { items: [coins(2, 11_250)], tenders: [taken] },
        'TRY',
        'lock-2',
        reader,
      );

      expect(prices).toEqual({ items: [11_300], tenders: [11_150] });
      expect(reader.valuable).toHaveBeenCalledTimes(2);
    });

    it('asks for each valuable of its own, however alike the rows', async () => {
      const scrap14: DraftTender = { ...scrap(3, 3_700), purity: '14K', label: '14K Hurda Altın' };
      const reader: TenantPriceReader = {
        product: vi.fn(),
        valuable: vi.fn(async (ref: ValuableRef) => (ref.purity === '14K' ? 3_750 : 5_905)),
      };

      const prices = await readTenantPrices(
        { items: [], tenders: [scrap(10, 5_900), scrap14] },
        'TRY',
        'lock-2',
        reader,
      );

      expect(prices.tenders).toEqual([5_905, 3_750]);
      expect(reader.valuable).toHaveBeenCalledTimes(2);
    });

    it('asks every barcoded piece for itself: one row is one piece', async () => {
      const reader: TenantPriceReader = {
        product: vi.fn(async (productId: number) => productId * 1_000),
        valuable: vi.fn(),
      };

      const prices = await readTenantPrices(
        { items: [piece(7, 6_900), piece(8, 7_900)], tenders: [] },
        'TRY',
        'lock-2',
        reader,
      );

      expect(prices.items).toEqual([7_000, 8_000]);
      expect(reader.product).toHaveBeenCalledTimes(2);
    });

    it('gives the renewal up when the one ask fails, naming the first row that wanted it', async () => {
      const first = scrap(10, 5_900);
      const reader: TenantPriceReader = {
        product: vi.fn(),
        valuable: vi.fn(async () => {
          throw new Error('offline');
        }),
      };

      const reading = readTenantPrices(
        { items: [], tenders: [first, scrap(4, 5_900, 5_800)] },
        'TRY',
        'lock-2',
        reader,
      );

      await expect(reading).rejects.toBeInstanceOf(LineNotRepriced);
      await expect(reading).rejects.toMatchObject({ line: first });
      expect(reader.valuable).toHaveBeenCalledTimes(1);
    });

    it('remembers nothing for the next renewal: another lock is asked again', async () => {
      const reader: TenantPriceReader = {
        product: vi.fn(),
        valuable: vi.fn(async (_ref, _side, rateLockId) =>
          rateLockId === 'lock-2' ? 5_905 : 5_950,
        ),
      };
      const basket = { items: [], tenders: [scrap(10, 5_900)] };

      const second = await readTenantPrices(basket, 'TRY', 'lock-2', reader);
      const third = await readTenantPrices(basket, 'TRY', 'lock-3', reader);

      expect(second.tenders).toEqual([5_905]);
      expect(third.tenders).toEqual([5_950]);
      expect(reader.valuable).toHaveBeenCalledTimes(2);
    });
  });
});

describe('renewalOf', () => {
  it('changes nothing the customer pays when the label did not move', () => {
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [cash(21_233.14)] },
      {
        items: [21_233.14],
        tenders: [null],
      },
    );

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_233.14 });
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 1, labelPrice: null });
  });

  it('moves a line at its label to the new one — "yeni fiyat"', () => {
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [] },
      {
        items: [21_240.02],
        tenders: [],
      },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.movedTotal).toBe(21_240.02);
    expect(renewal.moved.items[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
  });

  it('keeps the price and renews only the label — "eski fiyat kalsın"', () => {
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [] },
      {
        items: [21_240.02],
        tenders: [],
      },
    );

    // The figure the seller told the customer stands; the floor and the next renewal measure
    // against the new label.
    expect(renewal.keptTotal).toBe(21_233.14);
    expect(renewal.kept.items[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_240.02 });
  });

  it('never touches a price somebody argued, whichever way the seller answers', () => {
    const basket = { items: [piece(7, 21_233.14), piece(8, 15_500, 15_000)], tenders: [] };

    const renewal = renewalOf(basket, { items: [21_240.02, 15_520], tenders: [] });

    for (const side of [renewal.kept, renewal.moved]) {
      expect(side.items[1]).toMatchObject({ price: 15_000, labelPrice: 15_520 });
    }
    // The figures on the buttons are the lines at their label, and only those.
    expect(renewal.keptTotal).toBe(21_233.14);
    expect(renewal.movedTotal).toBe(21_240.02);
  });

  it('nets a trade-in the way the fiş does — given less taken', () => {
    // A ring out and hurda in, both off the gold rate: what moves for the customer is the difference.
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [scrap(10, 5_900)] },
      { items: [21_240.02], tenders: [5_901.9] },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.keptTotal).toBe(37_766.86);
    expect(renewal.movedTotal).toBe(37_778.98);
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 5_901.9, labelPrice: 5_901.9 });
  });

  it('states the difference as a magnitude when the till takes more than it gives', () => {
    // A çeyrek out against ten grams of hurda in: the net runs the other way, and the tenant is the
    // one paying it. The two buttons show what that comes to — "Yeni fiyat ₺47.800,00" — and never
    // a figure under zero.
    const renewal = renewalOf(
      { items: [coins(1, 11_250)], tenders: [scrap(10, 5_900)] },
      { items: [11_300], tenders: [5_910] },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.keptTotal).toBe(47_750);
    expect(renewal.movedTotal).toBe(47_800);
    expect(renewal.moved.items[0]).toMatchObject({ price: 11_300, labelPrice: 11_300 });
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 5_910, labelPrice: 5_910 });
  });

  it('states a new figure that runs the other way under zero, whichever way the old one ran', () => {
    // A ring out against hurda in, ₺10 apart: the customer was to pay ten. On the new lock the
    // hurda has outrun the ring and the tenant is the one paying fifteen. Two bare magnitudes —
    // "Yeni fiyat ₺15,00", "Eski fiyat ₺10,00 kalsın" — would read as the same payment grown by five.
    const customerPaid = renewalOf(
      { items: [piece(7, 1_000)], tenders: [scrap(1, 990)] },
      { items: [1_005], tenders: [1_020] },
    );

    expect(customerPaid.changed).toBe(true);
    expect(customerPaid.keptTotal).toBe(10);
    expect(customerPaid.movedTotal).toBe(-15);

    // And from the other side: the tenant was to pay fifty, and now the customer pays eighty.
    const tenantPaid = renewalOf(
      { items: [coins(1, 11_250)], tenders: [scrap(2, 5_650)] },
      { items: [11_400], tenders: [5_660] },
    );

    expect(tenantPaid.changed).toBe(true);
    expect(tenantPaid.keptTotal).toBe(50);
    expect(tenantPaid.movedTotal).toBe(-80);
  });

  it('states the new figure as a magnitude when the old one was nought, which runs neither way', () => {
    const renewal = renewalOf(
      { items: [piece(7, 1_000)], tenders: [scrap(1, 1_000)] },
      { items: [1_010], tenders: [1_030] },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.keptTotal).toBe(0);
    expect(renewal.movedTotal).toBe(20);
  });

  it('shows what is paid for the metal on a purchase, with nothing given at all', () => {
    // Hurda bought over the counter and nothing sold: the fiş has one side, and the figure asked
    // about is what the tenant pays for it.
    const renewal = renewalOf(
      { items: [], tenders: [scrap(10, 5_900)] },
      { items: [], tenders: [5_905] },
    );

    expect(renewal.changed).toBe(true);
    expect(renewal.keptTotal).toBe(59_000);
    expect(renewal.movedTotal).toBe(59_050);
    expect(renewal.kept.tenders[0]).toMatchObject({ price: 5_900, labelPrice: 5_905 });
    expect(renewal.moved.tenders[0]).toMatchObject({ price: 5_905, labelPrice: 5_905 });
  });

  it('moves both sides without asking when what the customer pays did not change', () => {
    // +10 on the ring, +10 on the hurda: the two cancel, and there is nothing to ask.
    const renewal = renewalOf(
      { items: [piece(7, 1_000)], tenders: [scrap(1, 500)] },
      { items: [1_010], tenders: [510] },
    );

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0].price).toBe(1_010);
    expect(renewal.moved.tenders[0].price).toBe(510);
  });

  it('never moves a lot, whose price is a figure somebody agreed', () => {
    const lot: DraftItem = { ...coins(3, 11_250), basis: 'Lot', price: 33_000 };

    const renewal = renewalOf({ items: [lot], tenders: [] }, { items: [11_300], tenders: [] });

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({
      basis: 'Lot',
      price: 33_000,
      labelPrice: 11_300,
    });
  });

  it('leaves a line where it was when nothing quotes it on the new lock', () => {
    const renewal = renewalOf(
      { items: [coins(2, 11_250)], tenders: [] },
      {
        items: [null],
        tenders: [],
      },
    );

    // No label to move to. It keeps its price, and is no longer at one.
    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 11_250, labelPrice: null });
  });

  it('a piece nothing can price on the new lock keeps its price and is offered at no figure', () => {
    // A label of zero would put "Yeni fiyat ₺0,00" on the filled button and move the piece to
    // nothing. It leaves with no label instead, exactly as a valuable nothing quotes does.
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14)], tenders: [] },
      {
        items: [null],
        tenders: [],
      },
    );

    for (const answer of [renewal.kept, renewal.moved]) {
      expect(answer.items[0]).toMatchObject({ price: 21_233.14, labelPrice: null });
      // Not judged against the label it came in with: the next renewal must not move it either.
      expect(isAtLabel(answer.items[0])).toBe(false);
    }
    expect(renewal.keptTotal).toBe(0);
    expect(renewal.movedTotal).toBe(0);
    expect(renewal.changed).toBe(false);
  });

  it('moves and counts only the piece the new lock can price', () => {
    const renewal = renewalOf(
      { items: [piece(7, 21_233.14), piece(8, 9_000)], tenders: [] },
      { items: [null, 9_010], tenders: [] },
    );

    expect(renewal.changed).toBe(true);
    // The figures on the buttons are the priced piece's alone.
    expect(renewal.keptTotal).toBe(9_000);
    expect(renewal.movedTotal).toBe(9_010);
    expect(renewal.moved.items[0]).toMatchObject({ price: 21_233.14, labelPrice: null });
    expect(renewal.moved.items[1]).toMatchObject({ price: 9_010, labelPrice: 9_010 });
    expect(renewal.kept.items[0]).toMatchObject({ price: 21_233.14, labelPrice: null });
    expect(renewal.kept.items[1]).toMatchObject({ price: 9_000, labelPrice: 9_010 });
  });

  it('gives a line that had no label the new one, and leaves its price alone', () => {
    const renewal = renewalOf(
      { items: [coins(1, null, 11_000)], tenders: [] },
      {
        items: [11_300],
        tenders: [],
      },
    );

    expect(renewal.changed).toBe(false);
    expect(renewal.moved.items[0]).toMatchObject({ price: 11_000, labelPrice: 11_300 });
  });
});
