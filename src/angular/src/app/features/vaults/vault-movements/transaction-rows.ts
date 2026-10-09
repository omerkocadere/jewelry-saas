import { formatDate } from '@angular/common';
import type {
  LegDto,
  ValuableRefDto,
  VaultMovementType,
  VaultTransactionDto,
  VaultTransactionLinkDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import {
  fineUnitOf,
  formattedLegTotals,
  toLegRows,
  type LegRow,
  type LegRowContext,
} from '@shared/legs/leg-rows';
import { signToneClass, type MetalUnit } from '@shared/money';
import { readEarning, type ShownEarning } from '@shared/ui';
import { valuableRefOf, type ValuableRef } from '@shared/valuables/valuable';

/** Where a transaction's number leads, already spelled as this app's route. */
export interface TransactionLink {
  readonly route: readonly unknown[];
  /** A transfer opens as a dialog on its list, named by `?detail=`; everything else is a page of its own. */
  readonly queryParams?: Readonly<Record<string, number>>;
  /**
   * Who or where is at the other end — the drawer a transfer went to, the customer a cari entry is
   * for. Null on a fiş: the server sends no label for one, since its number is the row's own.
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
  /**
   * What this drawer held of the leg's valuable right after the transaction, written in the valuable's
   * own unit — the "bakiye". Null where the leg never touched this drawer (a card at the bank, the
   * shelf, a debt), which holds none of it.
   */
  readonly balanceAfter: string | null;
}

/**
 * A hand-typed entry as it was typed — what "Düzelt" opens the entry dialog with, and what "İptal et"
 * names.
 */
export interface HandTypedEntry {
  /** The drawer's transaction header: what the server cancels or replaces. */
  readonly transactionId: number;
  /** Its "Hareket No" — `M` and the id — so the dialog and the confirmation name the same entry. */
  readonly number: string;
  readonly movementType: VaultMovementType;
  /** Each valuable and how much of it, as a positive magnitude — the direction is the type's. */
  readonly lines: readonly { readonly ref: ValuableRef; readonly quantity: number }[];
  readonly occurredAt: string;
  readonly description: string | null;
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
  /** The drawer this block is of — what its legs are "here" against, and its balances are of. */
  readonly vaultId: number;
  readonly vaultName: string;
  /** The "Hareket No" — the fiş number, or a letter and an id. */
  readonly number: string;
  readonly link: TransactionLink | null;
  /** What kind of transaction it is, in the shop's words — "Altın fişi", "Transfer", "Masraf". */
  readonly kindLabel: string;
  readonly occurredAt: string;
  /**
   * `yyyy-MM-dd` in the reader's own time zone — the day the phone files the card under, and nothing a
   * reader sees. Worked out with the row, so filing a page of rows under their days costs no date
   * formatting at all — see {@link groupByDay}.
   */
  readonly dayKey: string;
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
  /**
   * The entry itself, while it can still be corrected or taken back: a hand-typed entry that is not
   * cancelled. Null for everything else — a fiş, a transfer and a collection are undone where they
   * were made, and the server refuses them here (`Vault.Transaction.NotHandTyped`).
   */
  readonly entry: HandTypedEntry | null;
}

/**
 * What the mapper needs from the screen: a leg's own context, less the metal and the drawer — each
 * transaction says its own. A drawer's history lists gold, silver and fixed-cost fişler side by side,
 * and the history of several drawers lists blocks of different drawers: a leg is "here" when it is on
 * the drawer of the block it belongs to.
 */
export interface TransactionRowContext extends Omit<LegRowContext, 'metal' | 'vaultId'> {
  /**
   * The zone {@link TransactionRow.dayKey} is worked out in: an offset such as `'+0300'`, as
   * `formatDate` takes it. Omitted — as the screen omits it, and as its date pipe does — it is the
   * reader's own; a test pins one so the day it expects does not depend on where the test runs.
   */
  readonly timeZone?: string;
}

/** One calendar day of the history — the phone's heading over the cards under it. */
export interface TransactionDay {
  /** The rows' own {@link TransactionRow.dayKey}. */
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
 *
 * <p><b>`drawn` keeps what was already drawn.</b> A phone's history grows a page at a time and never
 * changes the transactions it already holds, so a row drawn once is drawn for good — "load more"
 * draws only the page that arrived, not every page before it again. The map belongs to the caller,
 * who hands over a fresh one whenever something a row is drawn from — the drawer, the coin names —
 * changes.</p>
 */
export function toTransactionRows(
  transactions: readonly VaultTransactionDto[],
  context: TransactionRowContext,
  drawn = new WeakMap<VaultTransactionDto, TransactionRow>(),
): TransactionRow[] {
  return transactions.map((transaction) => {
    let row = drawn.get(transaction);

    if (row === undefined) {
      row = toTransactionRow(transaction, context);
      drawn.set(transaction, row);
    }

    return row;
  });
}

function toTransactionRow(
  transaction: VaultTransactionDto,
  context: TransactionRowContext,
): TransactionRow {
  const metal = transaction.kind === null ? null : fineUnitOf(transaction.kind);
  const rows = toLegRows(transaction.legs, { ...context, metal, vaultId: transaction.vaultId });
  const profit = readEarning(transaction);

  return {
    id: transaction.id,
    vaultId: transaction.vaultId,
    vaultName: transaction.vaultName,
    number: transaction.number,
    link: linkOf(transaction.link),
    kindLabel: kindLabelOf(transaction, context.t),
    occurredAt: transaction.occurredAt,
    // The day the reader's own date pipe would print: the server writes UTC, so the date part of the
    // ISO string is the UTC day, and a sale at 01:30 in Istanbul would be filed under the day before.
    dayKey: formatDate(transaction.occurredAt, 'yyyy-MM-dd', context.locale, context.timeZone),
    isCancelled: transaction.isCancelled,
    profit,
    actor: transaction.legs.find((leg) => leg.actorFullName)?.actorFullName ?? null,
    note: noteOf(transaction.legs),
    legs: rows.map((row, index) =>
      withDirection(row, balanceAfterOf(transaction, transaction.legs[index], row, context)),
    ),
    totals: profit === null ? null : totalsOf(rows, metal, context),
    entry: entryOf(transaction),
  };
}

/**
 * The hand-typed entry a block is, read off its own legs — or null when it is anything else, or has
 * already been taken back.
 *
 * <p>Its legs are its movements: one per valuable, all of one type, plus — once it is cancelled — the
 * reversals, which `isCancelled` already rules out here.</p>
 */
function entryOf(transaction: VaultTransactionDto): HandTypedEntry | null {
  if (transaction.sourceKind !== 'Manual' || transaction.isCancelled) return null;

  const typed = transaction.legs.filter(
    (leg): leg is LegDto & { asset: ValuableRefDto; movementType: VaultMovementType } =>
      leg.asset !== null && leg.movementType !== null && leg.movementType !== 'Reversal',
  );

  if (typed.length === 0) return null;

  return {
    transactionId: transaction.id,
    number: transaction.number,
    movementType: typed[0].movementType,
    lines: typed.map(({ asset, quantity }) => ({
      ref: valuableRefOf(asset.kind, asset),
      quantity,
    })),
    occurredAt: transaction.occurredAt,
    description: typed.find((leg) => leg.description)?.description ?? null,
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
function linkOf(link: VaultTransactionLinkDto | null): TransactionLink | null {
  if (link === null) return null;

  const counterpart = link.label ?? null;

  switch (link.target) {
    case 'SaleDocument':
      return { route: ['/sales', link.id], counterpart };
    case 'VaultTransfer':
      return { route: ['/my-vault/transfers'], queryParams: { detail: link.id }, counterpart };
    case 'CounterpartyStatement':
      return { route: ['/counterparties', link.id, 'statement'], counterpart };
    case 'StockPurchase':
      return { route: ['/stock-purchases', link.id], counterpart };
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

function withDirection(row: LegRow, balanceAfter: string | null): TransactionLeg {
  const incoming = row.direction === 'in';
  const sign = incoming ? '+' : '−';

  return {
    ...row,
    signedQuantity: row.quantity === null ? null : `${sign}${row.quantity}`,
    quantityTone: signToneClass(incoming ? 1 : -1),
    balanceAfter,
  };
}

/**
 * The balance the server worked out for this leg, or null for a leg that did not touch this drawer.
 *
 * <p>A movement block's legs are matched by their own id — the server counts after each movement, so a
 * cancelled transfer reads as the debit and then the return. A fiş's legs come from its document and
 * have no movement to be matched to; the server counts one figure per valuable, so they are matched by
 * the valuable, and a fiş that took two ₺ tenders shows that one figure twice.</p>
 */
function balanceAfterOf(
  transaction: VaultTransactionDto,
  leg: LegDto,
  row: LegRow,
  { namer }: TransactionRowContext,
): string | null {
  if (row.place !== null || leg.asset === null) return null;

  const held =
    transaction.balancesAfter.find((b) => b.legId === leg.id) ??
    transaction.balancesAfter.find(
      (b) => b.legId === null && b.asset.assetKey === leg.asset?.assetKey,
    );

  return held ? namer.quantity(valuableRefOf(leg.asset.kind, leg.asset), held.quantity) : null;
}

/** Both sides or nothing: one side's total beside a blank would be half a subtraction. */
function totalsOf(
  rows: readonly LegRow[],
  metal: MetalUnit | null,
  { locale, t }: TransactionRowContext,
): TransactionTotals | null {
  if (metal === null) return null;

  const { outgoing, incoming } = formattedLegTotals(rows, metal, locale, t);

  return outgoing === null || incoming === null ? null : { outgoing, incoming };
}

/**
 * Cuts an already-ordered list where the day changes — in either direction the list was sorted.
 *
 * <p>One pass, no sorting: re-ordering here would undo the order the reader asked the server for.</p>
 *
 * <p><b>The day is the reader's own</b> — each row's {@link TransactionRow.dayKey}, worked out the
 * way the heading's date pipe works it out.</p>
 */
export function groupByDay(rows: readonly TransactionRow[]): TransactionDay[] {
  const days: { key: string; occurredAt: string; rows: TransactionRow[] }[] = [];

  for (const row of rows) {
    const key = row.dayKey;
    const open = days.at(-1);

    if (open?.key === key) {
      open.rows.push(row);
    } else {
      days.push({ key, occurredAt: row.occurredAt, rows: [row] });
    }
  }

  return days;
}
