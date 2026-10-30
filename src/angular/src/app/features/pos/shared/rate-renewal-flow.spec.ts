import { signal } from '@angular/core';
import type { DisplayCurrency, RateLockDto } from '@core/api/models';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { TenantPriceReader } from './rate-renewal';
import { RateRenewalFlow } from './rate-renewal-flow';
import { isAtLabel, SaleDraft, type DraftItem, type DraftTender } from './sale-draft';

/** The holder's own count: ten minutes, less its five-second margin. */
const HELD_FOR_MS = 595_000;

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

/** Hurda taken in. */
const scrap = (quantity: number, labelPrice: number): DraftTender => ({
  tenderKind: 'Gold',
  currency: null,
  purity: '22K',
  goldCoinId: null,
  quantity,
  basis: 'PerUnit',
  price: labelPrice,
  labelPrice,
  card: null,
  settlementVaultId: null,
  bankAccountLabel: null,
  description: null,
  label: '22K Hurda Altın',
});

/** What the tenant asks for each piece on the lock being read — a figure, nothing, or a failure. */
type Labels = Record<number, number | null | Error>;

/**
 * A basket on lock-1 holding `items`, and a flow over it. `labels` is what the next renewal reads
 * for each piece; a test changes it between renewals. Hurda is read at `scrapPrice`.
 */
async function counter(items: DraftItem[], labels: Labels, scrapPrice: number | null = null) {
  let opened = 0;
  const failing = { open: false };

  /** A server handing out lock-1, lock-2, … for ten minutes each — or refusing, while told to. */
  const open = vi.fn(async (): Promise<RateLockDto> => {
    if (failing.open) throw new Error('the lock would not open');

    return { id: `lock-${++opened}`, expiresAt: '2026-10-04T09:10:00Z', lifetimeSeconds: 600 };
  });

  const draft = new SaleDraft(signal<DisplayCurrency>('TRY').asReadonly(), () => [], open);
  await draft.lockForPricing();
  for (const item of items) draft.addItem(item);

  const prices = { labels, scrap: scrapPrice };

  const reader = {
    product: vi.fn(async (productId: number) => {
      const label = prices.labels[productId];
      if (label instanceof Error) throw label;

      return label;
    }),
    valuable: vi.fn(async () => prices.scrap),
  } satisfies TenantPriceReader;

  const reports = { lineNotRepriced: vi.fn(), interrupted: vi.fn() };

  return {
    draft,
    open,
    failing,
    prices,
    reader,
    reports,
    flow: new RateRenewalFlow(draft, reader, reports),
  };
}

/** Both arrays, as they are — to hold a later basket against, by identity. */
const arraysOf = (draft: SaleDraft) => ({ items: draft.items(), tenders: draft.tenders() });

/**
 * Makes a piece's read wait until the test answers it, so a test can look at — and act on — a
 * renewal that has its new lock and is still reading. `reached` resolves once the read is out.
 */
function holdRead(reader: Awaited<ReturnType<typeof counter>>['reader']) {
  let answer!: (label: number) => void;
  let asked!: () => void;
  const reached = new Promise<void>((resolve) => (asked = resolve));

  reader.product.mockImplementation(() => {
    asked();
    return new Promise<number>((resolve) => (answer = resolve));
  });

  return { reached, answer: (label: number) => answer(label) };
}

/**
 * Renewing the basket's rate, from the tap to the answer.
 *
 * <p>The rule everything here pins: <b>the question is put before anything is written</b>. A basket
 * whose total would change stays exactly as it was until the seller answers, so a question nobody
 * answered — its lock ran out, the basket was edited under it — can be asked again, of lines that
 * still stand at their labels. Written first and asked after, those lines were no longer at their
 * labels, the next renewal found nothing to ask, and old prices were sealed at a newer rate.</p>
 */
describe('RateRenewalFlow', () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('says "Kur eskidi" for a basket whose lock has lapsed, and never for an empty one', async () => {
    const { flow } = await counter([piece(7, 21_233.14)], {});
    const empty = await counter([], {});

    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(true);

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(flow.mustRenew()).toBe(true);
    expect(flow.readyToSeal()).toBe(false);
    // The empty basket's lock has lapsed as well: it is the basket that makes the difference.
    expect(empty.draft.rateLock.expired()).toBe(true);
    expect(empty.flow.mustRenew()).toBe(false);
  });

  it('renews an empty basket whose lock has lapsed: a new lock, nothing read, nothing said', async () => {
    // The tap the rate read-out offers when the bar does not: a tray was opened, nothing was taken
    // from it, and ten minutes went by. Nothing was priced on that lock, so there is nothing to
    // read again and nothing to ask.
    const { draft, flow, open, reader, reports } = await counter([], {});
    vi.advanceTimersByTime(HELD_FOR_MS);
    expect(draft.rateLock.expired()).toBe(true);

    await flow.renew();

    expect(open).toHaveBeenCalledTimes(2);
    expect(draft.rateLock.liveId()).toBe('lock-2');
    expect(draft.rateLock.expired()).toBe(false);
    expect(draft.isEmpty()).toBe(true);
    expect(reader.product).not.toHaveBeenCalled();
    expect(reader.valuable).not.toHaveBeenCalled();
    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(true);
    expect(reports.lineNotRepriced).not.toHaveBeenCalled();
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it('installs an unchanged total without a question, and the basket can be sealed again', async () => {
    // +10 on the ring, +10 on the hurda: what the customer pays is the same, so there is nothing to
    // ask — and both lines move to their new labels.
    const { draft, flow, reports } = await counter([piece(7, 1_000)], { 7: 1_010 }, 510);
    draft.addTender(scrap(1, 500));
    vi.advanceTimersByTime(HELD_FOR_MS);

    await flow.renew();

    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(true);
    expect(draft.items()[0]).toMatchObject({ price: 1_010, labelPrice: 1_010 });
    expect(draft.tenders()[0]).toMatchObject({ price: 510, labelPrice: 510 });
    expect(draft.rateLock.liveId()).toBe('lock-2');
    expect(reports.lineNotRepriced).not.toHaveBeenCalled();
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it('writes nothing and puts the question when the total changed', async () => {
    const { draft, flow } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    const before = arraysOf(draft);
    vi.advanceTimersByTime(HELD_FOR_MS);

    await flow.renew();

    expect(flow.offer()).toEqual({ moved: 21_240.02, kept: 21_233.14 });
    // The very arrays the seller left, with the old label on the line: still at it.
    expect(draft.items()).toBe(before.items);
    expect(draft.tenders()).toBe(before.tenders);
    expect(draft.items()[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_233.14 });
    // Asked, not answered: neither "Kur eskidi" nor a fiş.
    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(false);
  });

  it('"Yeni fiyat" moves the lines at their label and leaves a hand-edited one', async () => {
    const { draft, flow } = await counter([piece(7, 21_233.14), piece(8, 15_500, 15_000)], {
      7: 21_240.02,
      8: 15_520,
    });
    await flow.renew();

    flow.acceptNewPrices();

    expect(draft.items()[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
    expect(draft.items()[1]).toMatchObject({ price: 15_000, labelPrice: 15_520 });
    expect(flow.offer()).toBeNull();
    expect(flow.readyToSeal()).toBe(true);
  });

  it('"Eski fiyat kalsın" keeps every price and renews every label', async () => {
    const { draft, flow } = await counter([piece(7, 21_233.14), piece(8, 15_500, 15_000)], {
      7: 21_240.02,
      8: 15_520,
    });
    await flow.renew();

    flow.keepOldPrices();

    expect(draft.items()[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_240.02 });
    expect(draft.items()[1]).toMatchObject({ price: 15_000, labelPrice: 15_520 });
    expect(flow.offer()).toBeNull();
    expect(flow.readyToSeal()).toBe(true);
  });

  it('asks again, of lines still at their labels, when the question’s own lock ran out unanswered', async () => {
    // The finding this pins. The labels used to be renewed before the question was put, so after
    // this lapse the ring was no longer "at its label", the next renewal found nothing to ask, and
    // "Tamamla" came back at the old price on a newer rate without anyone having answered.
    const { draft, flow, prices } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    const before = arraysOf(draft);
    await flow.renew();
    expect(flow.offer()).not.toBeNull();

    vi.advanceTimersByTime(HELD_FOR_MS);

    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(true);
    expect(flow.readyToSeal()).toBe(false);
    expect(draft.items()).toBe(before.items);
    expect(isAtLabel(draft.items()[0])).toBe(true);

    prices.labels = { 7: 21_250 };
    await flow.renew();

    expect(flow.offer()).toEqual({ moved: 21_250, kept: 21_233.14 });
    expect(flow.mustRenew()).toBe(false);
    expect(draft.items()).toBe(before.items);
  });

  it('voids a question the moment the basket is written, and seals nothing until a renewal goes through', async () => {
    const { draft, flow, prices } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    await flow.renew();

    // Another piece, scanned while the two buttons were up. The lock is still good: only the
    // question is not about this basket any more.
    draft.addItem(piece(9, 5_000));

    expect(flow.offer()).toBeNull();
    expect(draft.rateStale()).toBe(false);
    expect(flow.mustRenew()).toBe(true);
    expect(flow.readyToSeal()).toBe(false);

    prices.labels = { 7: 21_240.02, 9: 5_000 };
    await flow.renew();

    // Asked again, of the basket as it is now.
    expect(flow.offer()).toEqual({ moved: 26_240.02, kept: 26_233.14 });
    expect(flow.readyToSeal()).toBe(false);

    flow.acceptNewPrices();

    expect(flow.readyToSeal()).toBe(true);
    expect(draft.items()[0]).toMatchObject({ price: 21_240.02, labelPrice: 21_240.02 });
  });

  it('lets go of a question once the lines it was asked about are gone', async () => {
    // Void binds the lines that still carry the old lock's prices. Emptied, the basket has none;
    // filled again, it took a new lock for its first pricing action and is priced on that.
    const { draft, flow } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    await flow.renew();

    draft.removeItem(0);

    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(false);

    expect(await draft.lockForPricing()).toBe('lock-3');
    draft.addItem(piece(9, 5_000));

    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(true);
  });

  it('re-asks from the untouched basket when the rate is renewed while a question is up', async () => {
    // The read-out's own "Kuru yenile", tapped with the two buttons on screen.
    const { draft, flow, open, prices } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    const before = arraysOf(draft);
    await flow.renew();

    prices.labels = { 7: 21_245 };
    await flow.renew();

    expect(open).toHaveBeenCalledTimes(3);
    expect(flow.offer()).toEqual({ moved: 21_245, kept: 21_233.14 });
    expect(draft.items()).toBe(before.items);
    expect(draft.rateLock.liveId()).toBe('lock-3');
  });

  it('is in progress and nothing else while its lines are being read: no figures, no fiş', async () => {
    // What the bar draws from: one state at a time. The question that was up belongs to the lock
    // the basket has just left, so its buttons are gone for the length of the read.
    const { flow, reader } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    await flow.renew();
    const read = holdRead(reader);

    const renewing = flow.renew();

    // From the tap itself, before the new lock is even here.
    expect(flow.renewing()).toBe(true);
    expect(flow.offer()).toBeNull();

    await read.reached;

    expect(flow.renewing()).toBe(true);
    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(false);

    read.answer(21_245);
    await renewing;

    expect(flow.renewing()).toBe(false);
    expect(flow.offer()).toEqual({ moved: 21_245, kept: 21_233.14 });
  });

  it('gives the new lock up, writes nothing and names the line when one cannot be read', async () => {
    const lost = piece(8, 9_000);
    const { draft, flow, reports } = await counter([piece(7, 21_233.14), lost], {
      7: 21_240.02,
      8: new Error('gone'),
    });
    const before = arraysOf(draft);
    vi.advanceTimersByTime(HELD_FOR_MS);

    await flow.renew();

    expect(draft.items()).toBe(before.items);
    expect(draft.rateLock.id()).toBe('lock-2');
    expect(draft.rateLock.expired()).toBe(true);
    expect(flow.offer()).toBeNull();
    expect(flow.mustRenew()).toBe(true);
    expect(flow.renewing()).toBe(false);
    expect(reports.lineNotRepriced).toHaveBeenCalledTimes(1);
    expect(reports.lineNotRepriced).toHaveBeenCalledWith(lost);
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it.each([
    ['a total that would have changed', 21_240.02],
    ['a total that would not', 21_233.14],
  ])(
    'gives the new lock up and says so once when the basket changed while its prices were on their way — %s',
    async (_, label) => {
      // The other finding: this used to end in a spinner that came back to "Kur eskidi" with no
      // word about why.
      const { draft, flow, reader, reports } = await counter([piece(7, 21_233.14)], {});
      const read = holdRead(reader);
      vi.advanceTimersByTime(HELD_FOR_MS);

      const renewing = flow.renew();
      await read.reached;

      draft.addItem(piece(9, 5_000));
      const after = arraysOf(draft);
      read.answer(label);
      await renewing;

      expect(draft.items()).toBe(after.items);
      expect(draft.items()[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_233.14 });
      expect(draft.rateLock.id()).toBe('lock-2');
      expect(draft.rateLock.expired()).toBe(true);
      expect(flow.offer()).toBeNull();
      expect(flow.mustRenew()).toBe(true);
      expect(reports.interrupted).toHaveBeenCalledTimes(1);
      expect(reports.lineNotRepriced).not.toHaveBeenCalled();
    },
  );

  it.each([
    ['a total that would have changed', 21_240.02],
    ['a total that would not', 21_233.14],
  ])(
    'gives the new lock up and says nothing when the basket was emptied while its prices were on their way — %s',
    async (_, label) => {
      // The only line taken off while the renewal was reading it. "Sepet değişti. Kuru yeniden
      // yenile." would be an instruction over an empty basket: there is nothing left to renew.
      const { draft, flow, reader, reports } = await counter([piece(7, 21_233.14)], {});
      const read = holdRead(reader);
      vi.advanceTimersByTime(HELD_FOR_MS);

      const renewing = flow.renew();
      await read.reached;

      draft.removeItem(0);
      read.answer(label);
      await renewing;

      expect(reports.interrupted).not.toHaveBeenCalled();
      expect(reports.lineNotRepriced).not.toHaveBeenCalled();
      expect(draft.isEmpty()).toBe(true);
      // The lock is given up all the same: nothing was priced on it, and nothing will be.
      expect(draft.rateLock.id()).toBe('lock-2');
      expect(draft.rateLock.expired()).toBe(true);
      // An empty basket is never stale — its next pricing action takes a new lock.
      expect(flow.offer()).toBeNull();
      expect(flow.mustRenew()).toBe(false);
      expect(await draft.lockForPricing()).toBe('lock-3');
    },
  );

  it.each([
    ['"Yeni fiyat"', (flow: RateRenewalFlow) => flow.acceptNewPrices()],
    ['"Eski fiyat kalsın"', (flow: RateRenewalFlow) => flow.keepOldPrices()],
  ])(
    'writes nothing, says so once and is back at "Kur eskidi" when the basket refuses %s',
    async (_, answerIt) => {
      const { draft, flow, reports } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
      await flow.renew();
      draft.addItem(piece(9, 5_000));
      const after = arraysOf(draft);

      answerIt(flow);

      expect(draft.items()).toBe(after.items);
      expect(draft.items()[0]).toMatchObject({ price: 21_233.14, labelPrice: 21_233.14 });
      expect(reports.interrupted).toHaveBeenCalledTimes(1);
      expect(draft.rateLock.expired()).toBe(true);
      expect(flow.mustRenew()).toBe(true);
      expect(flow.readyToSeal()).toBe(false);
    },
  );

  it('keeps a lapsed basket as it was, and reports nothing itself, when no lock will open', async () => {
    // The interceptor has said why. Nothing was dropped, and the same button is the way through.
    const { draft, flow, failing, reader, reports } = await counter([piece(7, 21_233.14)], {});
    const before = arraysOf(draft);
    vi.advanceTimersByTime(HELD_FOR_MS);
    failing.open = true;

    await flow.renew();

    expect(draft.items()).toBe(before.items);
    expect(draft.rateLock.id()).toBe('lock-1');
    expect(flow.mustRenew()).toBe(true);
    expect(flow.renewing()).toBe(false);
    expect(reader.product).not.toHaveBeenCalled();
    expect(reports.lineNotRepriced).not.toHaveBeenCalled();
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it('keeps the question that was up when the lock to re-ask it on will not open', async () => {
    const { draft, flow, failing, reports } = await counter([piece(7, 21_233.14)], {
      7: 21_240.02,
    });
    await flow.renew();
    failing.open = true;

    await flow.renew();

    // Still on the lock the question was read on, and it is still good.
    expect(draft.rateLock.liveId()).toBe('lock-2');
    expect(flow.offer()).toEqual({ moved: 21_240.02, kept: 21_233.14 });
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it('starts one renewal for two taps in a row', async () => {
    const { flow, open, reader } = await counter([piece(7, 21_233.14)], { 7: 21_240.02 });
    vi.advanceTimersByTime(HELD_FOR_MS);

    await Promise.all([flow.renew(), flow.renew()]);

    // The basket's first lock, and one more.
    expect(open).toHaveBeenCalledTimes(2);
    expect(reader.product).toHaveBeenCalledTimes(1);
  });

  it('answers nothing where no question is up', async () => {
    const { draft, flow, reports } = await counter([piece(7, 21_233.14)], {});
    const before = arraysOf(draft);

    flow.acceptNewPrices();
    flow.keepOldPrices();

    expect(draft.items()).toBe(before.items);
    expect(draft.rateLock.liveId()).toBe('lock-1');
    expect(reports.interrupted).not.toHaveBeenCalled();
  });

  it('is the way through for a basket whose own lock would not open as it began', async () => {
    // "Havale" saved as the first line, and the lock the basket takes for itself fails to open. It
    // holds a line and no lock: not sealed on one "Tamamla" would open unseen, and not stuck — the
    // same button that renews a lapsed rate takes its lock, with nothing to read and nothing to ask.
    const { draft, flow, open, failing, reader, reports } = await counter([], {});
    const transfer: DraftTender = {
      ...scrap(5_000, 1),
      tenderKind: 'BankTransfer',
      currency: 'TRY',
      purity: null,
      labelPrice: null,
      settlementVaultId: 12,
      bankAccountLabel: 'Garanti TL',
      label: 'TL',
    };
    failing.open = true;
    draft.addTender(transfer);
    await vi.advanceTimersByTimeAsync(0);

    expect(draft.rateLock.id()).toBeNull();
    expect(flow.mustRenew()).toBe(true);
    expect(flow.readyToSeal()).toBe(false);

    failing.open = false;
    await flow.renew();

    expect(flow.mustRenew()).toBe(false);
    expect(flow.readyToSeal()).toBe(true);
    expect(draft.tenders()).toEqual([transfer]);
    expect(await draft.lockForSealing()).toBe(draft.rateLock.liveId());
    // The empty basket's first lock, the one that would not open, and the renewal's.
    expect(open).toHaveBeenCalledTimes(3);
    expect(reader.valuable).not.toHaveBeenCalled();
    expect(reports.lineNotRepriced).not.toHaveBeenCalled();
    expect(reports.interrupted).not.toHaveBeenCalled();
  });
});
