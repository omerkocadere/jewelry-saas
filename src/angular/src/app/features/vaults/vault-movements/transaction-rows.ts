import { formatDate } from '@angular/common';
import type { LegDto, VaultTransactionDto, VaultTransactionLinkDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { fineUnitOf, legTotals, toLegRows, type LegRow } from '@shared/legs/leg-rows';
import { formatFine, signToneClass, type MetalUnit } from '@shared/money';
import { readEarning, shownEarning, type ShownEarning } from '@shared/ui';
import type { ValuableNamer } from '@shared/valuables/valuable';

/** Where a transaction's number leads, already spelled as this app's route. */
export interface TransactionLink {
  readonly route: readonly unknown[];
  /**
   * Who or where is at the other end — the drawer a transfer went to, the customer a cari entry is
   * for. Null on a fiş, whose link label is its number and would only repeat it.
   */
  readonly counterpart: string | null;
}

/**
 * One leg of a transaction, as a drawer's history draws it: the fiş's own row, plus what crossed
 * written with its direction.
 */
export interface TransactionLeg extends LegRow {
  /**
   * {@link LegRow.quantity} with its sign: `+2,60 gr`, `−₺5.000,00`. Null where that is.
   *
   * <p>A sign rather than colour alone, which never carries meaning by itself; U+2212 rather than a
   * hyphen, so it lines up with the digits in a tabular column. The amount beside it stays unsigned —
   * it is a price, and "−₺12.000" on a ring sold reads as a loss.</p>
   */
  readonly signedQuantity: string | null;
  /**
   * Arriving is the ordinary good — the drawer holds more. Emphatically not `balanceToneClass`,
   * which colours debts and would paint an incoming ₺2.000 red.
   */
  readonly quantityTone: string;
}

/** The has that left and the has that arrived on a metal fiş — what its profit is the difference of. */
export interface TransactionTotals {
  readonly outgoing: string;
  readonly incoming: string;
}

/**
 * One transaction on a drawer's history, with every decision already made — the block a phone draws
 * as a card and a desk as rows under one merged cell.
 */
export interface TransactionRow {
  /** The drawer's transaction header: unique on the list and stable across pages. */
  readonly id: number;
  /** The "Hareket No" — the fiş number, or a letter and an id. */
  readonly number: string;
  readonly link: TransactionLink | null;
  /** What kind of transaction it is, in the shop's words — "Altın fişi", "Transfer", "Masraf". */
  readonly kindLabel: string;
  readonly occurredAt: string;
  readonly isCancelled: boolean;
  /**
   * What the fiş earned — a figure per unit, or that it could not be worked out — or null, when the
   * block prints no profit and no placeholder for one: anything but a fiş, a fiş for a reader who
   * may not see earnings, and a cancelled fiş, which earned nothing. See `readEarning`.
   */
  readonly profit: ShownEarning | null;
  /** Who rang it up or typed it. */
  readonly actor: string | null;
  /** What was typed against a hand-posted movement — "Kira", "Sayım farkı". */
  readonly note: string | null;
  readonly legs: readonly TransactionLeg[];
  /**
   * Çıkan and Giren in has, under the profit they explain. Only on a metal fiş whose every leg was
   * valued — a seller's payload carries no has values, so it never has any — and never where no
   * profit is printed: the two sides of a subtraction whose result is withheld would hand the reader
   * the result.
   */
  readonly totals: TransactionTotals | null;
}

/** What the mapper needs from the screen. */
export interface TransactionRowContext {
  /** The drawer the history is about. A leg anywhere else names its place. */
  readonly vaultId: number;
  readonly locale: string;
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/** One calendar day of the history — the phone's heading over the cards under it. */
export interface TransactionDay {
  /** `yyyy-MM-dd` in the reader's own time zone — the grouping key, nothing a reader sees. */
  readonly key: string;
  /** A timestamp from that day, for the heading's own date formatting. */
  readonly occurredAt: string;
  readonly rows: readonly TransactionRow[];
}

/**
 * The page's transactions as the screen draws them, in the server's order.
 *
 * <p><b>Nothing here re-orders or re-derives.</b> The server pages, filters and sorts by transaction
 * and keeps each one's legs in the order it reads; the legs come from `shared/legs/leg-rows.ts`, the
 * same rows the fiş screen draws; and the profit is the fiş's stored figure, printed through
 * `ProfitAmounts` — never a subtraction of the legs.</p>
 */
export function toTransactionRows(
  transactions: readonly VaultTransactionDto[],
  context: TransactionRowContext,
): TransactionRow[] {
  return transactions.map((transaction) => toTransactionRow(transaction, context));
}

function toTransactionRow(
  transaction: VaultTransactionDto,
  context: TransactionRowContext,
): TransactionRow {
  const metal = transaction.kind === null ? null : fineUnitOf(transaction.kind);
  const rows = toLegRows(transaction.legs, { ...context, metal });
  const profit = shownEarning(readEarning(transaction));

  return {
    id: transaction.id,
    number: transaction.number,
    link: linkOf(transaction.link, transaction.number),
    kindLabel: kindLabelOf(transaction, context.t),
    occurredAt: transaction.occurredAt,
    isCancelled: transaction.isCancelled,
    profit,
    actor: transaction.legs.find((leg) => leg.actorFullName)?.actorFullName ?? null,
    note: noteOf(transaction.legs),
    legs: rows.map(withDirection),
    totals: profit === null ? null : totalsOf(rows, metal, context),
  };
}

/**
 * A fiş by its register; a hand-typed row by why it was typed; the rest by what wrote them.
 *
 * <p>A hand-typed transaction has one movement type however many valuables it names, and that type
 * is the whole answer to "why did ₺5.000 leave" — "Masraf", "Devir" — where "Elle kayıt" would only
 * say who wrote it.</p>
 */
function kindLabelOf(transaction: VaultTransactionDto, t: TranslateFn): string {
  if (transaction.kind !== null) return t(`sale.kind.${transaction.kind}`);

  const typed =
    transaction.sourceKind === 'Manual'
      ? transaction.legs.find((leg) => leg.movementType !== null)?.movementType
      : undefined;

  return typed
    ? t(`vault.movementType.${typed}`)
    : t(`vaultMovements.kind.${transaction.sourceKind}`);
}

/**
 * <p>The server sends a target and an id, never a URL — and the id is the thing to <b>open</b>, which
 * on a collection is the customer rather than the ledger entry the movement came from.</p>
 */
function linkOf(link: VaultTransactionLinkDto | null, number: string): TransactionLink | null {
  if (link === null) return null;

  const counterpart = link.label === number ? null : link.label;

  switch (link.target) {
    case 'SaleDocument':
      return { route: ['/sales', link.id], counterpart };
    case 'VaultTransfer':
      return { route: ['/my-vault/transfers', link.id], counterpart };
    case 'CustomerStatement':
      return { route: ['/customers', link.id, 'statement'], counterpart };
  }
}

/**
 * What was typed against the transaction's own movements, each once.
 *
 * <p>Movement legs only: a fiş's line notes belong to the fiş, which is one tap away.</p>
 */
function noteOf(legs: readonly LegDto[]): string | null {
  const notes = new Set(
    legs.flatMap((leg) =>
      leg.kind === 'VaultMovement' && leg.description ? [leg.description] : [],
    ),
  );

  return notes.size === 0 ? null : [...notes].join(' · ');
}

function withDirection(row: LegRow): TransactionLeg {
  const incoming = row.direction === 'in';
  const sign = incoming ? '+' : '−';

  return {
    ...row,
    signedQuantity: row.quantity === null ? null : `${sign}${row.quantity}`,
    quantityTone: signToneClass(incoming ? 1 : -1),
  };
}

function totalsOf(
  rows: readonly LegRow[],
  metal: MetalUnit | null,
  { locale, t }: TransactionRowContext,
): TransactionTotals | null {
  if (metal === null) return null;

  const { outgoing, incoming } = legTotals(rows);

  if (outgoing === null || incoming === null) return null;

  return {
    outgoing: formatFine(outgoing, metal, locale, t),
    incoming: formatFine(incoming, metal, locale, t),
  };
}

/**
 * Cuts an already-ordered list where the day changes — in either direction the list was sorted.
 *
 * <p>One pass, no sorting: re-ordering here would undo the order the reader asked the server for.</p>
 *
 * <p><b>The day is the reader's own</b>, worked out the way the heading's date pipe works it out. The
 * server writes UTC, so the date part of the ISO string is the UTC day: a sale at 01:30 in Istanbul
 * is the previous UTC day, and would have been filed under a heading that names another date.</p>
 *
 * @param timeZone An offset such as `'+0300'`, as `formatDate` takes it. Omitted — as the screen
 *   omits it, and as its date pipe does — it is the reader's own; a test pins one so the day it
 *   expects does not depend on where the test runs.
 */
export function groupByDay(
  rows: readonly TransactionRow[],
  locale: string,
  timeZone?: string,
): TransactionDay[] {
  const days: { key: string; occurredAt: string; rows: TransactionRow[] }[] = [];

  for (const row of rows) {
    const key = formatDate(row.occurredAt, 'yyyy-MM-dd', locale, timeZone);
    const open = days.at(-1);

    if (open?.key === key) {
      open.rows.push(row);
    } else {
      days.push({ key, occurredAt: row.occurredAt, rows: [row] });
    }
  }

  return days;
}
