import type {
  LegDto,
  VaultMovementType,
  VaultTransactionDto,
  VaultTransactionLinkDto,
} from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { signToneClass } from '@shared/money';
import { kindIcon, ValuableNamer } from '@shared/valuables/valuable';

/** How loudly a movement type reads. See {@link causeSeverity}. */
export type CauseSeverity = 'danger' | 'secondary';

/** Where a row leads, already spelled as this app's route. */
export interface DrawerLink {
  readonly route: readonly unknown[];
  readonly label: string;
}

/**
 * One line of a drawer's history, with every decision already made.
 *
 * <p>The template renders and decides nothing — the same shape `shared/legs/leg-rows.ts` gives a fiş, and
 * for the same reason: five methods called from a template are five computations nobody can test
 * without rendering the screen, re-run on every change-detection pass.</p>
 */
export interface DrawerRow {
  /** The transaction and the leg — unique across the page. */
  readonly id: string;
  readonly icon: string;
  /** What moved — "Türk Lirası", "14K Hurda Altın". */
  readonly label: string;
  /** Signed and in the valuable's own unit: `+₺2.000,00`, `−2,60 gr`. */
  readonly quantity: string;
  readonly quantityTone: string;
  /** Why the row exists, in the shop's words. Never the direction — the sign carries that. */
  readonly cause: string;
  readonly causeSeverity: CauseSeverity;
  readonly occurredAt: string;
  readonly link: DrawerLink | null;
  readonly actor: string | null;
  readonly description: string | null;
}

/**
 * One calendar day of a drawer's history.
 *
 * <p>The phone reads this instead of a date on every row: twenty-six movements printed the date
 * twenty-six times, mid-sentence, and a reader looking for "what happened on the 7th" had to read
 * every line to find where the 7th began.</p>
 */
export interface DrawerDay {
  /** The day itself, as `yyyy-MM-dd` — the grouping key and nothing a reader sees. */
  readonly key: string;
  /** A timestamp from that day, for the heading's own date formatting. */
  readonly occurredAt: string;
  readonly rows: readonly DrawerRow[];
}

/** What the mapper needs from the screen: how to name a valuable, and how to say a word. */
export interface DrawerRowContext {
  readonly namer: ValuableNamer;
  readonly t: TranslateFn;
}

/**
 * Cuts an already-ordered list where the day changes.
 *
 * <p>One pass, no sorting. The server orders the transactions and keeps each one's legs together, and
 * re-ordering here would pull a transaction's legs apart.</p>
 *
 * <p>The key is cut off the ISO timestamp rather than built from a `Date`: the string is already the
 * calendar day the server meant, and parsing it into local time can move a late-evening movement into
 * the next day's heading.</p>
 */
export function groupByDay(rows: readonly DrawerRow[]): DrawerDay[] {
  const days: DrawerDay[] = [];

  for (const row of rows) {
    const key = row.occurredAt.slice(0, 10);
    const open = days.at(-1);

    if (open?.key === key) {
      (open.rows as DrawerRow[]).push(row);
    } else {
      days.push({ key, occurredAt: row.occurredAt, rows: [row] });
    }
  }

  return days;
}

/**
 * Every leg of every transaction, one row each, in the server's order.
 *
 * <p>An interim flattening: the history now arrives as transactions, and until the screen draws them
 * as blocks each leg is a row stamped with its transaction's time and link.</p>
 */
export function toDrawerRows(
  transactions: readonly VaultTransactionDto[],
  context: DrawerRowContext,
): DrawerRow[] {
  return transactions.flatMap((transaction) =>
    transaction.legs.map((leg) => toDrawerRow(transaction, leg, context)),
  );
}

function toDrawerRow(
  transaction: VaultTransactionDto,
  leg: LegDto,
  context: DrawerRowContext,
): DrawerRow {
  const { namer, t } = context;
  const cause = causeOf(leg);

  return {
    id: `${transaction.id}/${leg.id}`,
    icon: leg.asset ? kindIcon(leg.asset.kind) : 'pi-tag',
    label: leg.asset
      ? namer.label(leg.asset)
      : (leg.productName ?? leg.productCode ?? transaction.number),
    quantity: signedQuantity(leg, context),
    // Arriving means the drawer holds more, which is good — the ordinary rule. Emphatically NOT
    // `balanceToneClass`: that one colours debts, where a positive number is money owed to the shop
    // and therefore the thing to chase, and it paints an incoming ₺2.000 red.
    quantityTone: signToneClass(leg.direction === 'In' ? 1 : -1),
    cause: t(`vault.movementType.${cause}`),
    causeSeverity: causeSeverity(cause),
    occurredAt: transaction.occurredAt,
    link: toLink(transaction.link),
    actor: leg.actorFullName || null,
    description: leg.description || null,
  };
}

/** A movement leg says why it moved; a fiş leg is a sale's tender or its item. */
function causeOf(leg: LegDto): VaultMovementType {
  return leg.movementType ?? (leg.direction === 'In' ? 'SaleTender' : 'SaleItemOut');
}

/**
 * How loudly a movement type reads, and only one reads loudly.
 *
 * <p>A cancellation undid something: that is the row somebody scanning a drawer's history is hunting
 * for. The rest are ordinary trade and hand-posting, and colouring them would put a second colour
 * vocabulary next to the amount's own green and red — where green already means "the drawer holds
 * more" and would then also mean "this was a sale".</p>
 */
function causeSeverity(type: VaultMovementType): CauseSeverity {
  return type === 'Reversal' ? 'danger' : 'secondary';
}

/**
 * The quantity with an explicit sign: `+5 adet`, `−12.400,00 ₺`.
 *
 * <p>A sign rather than a word beside it: direction cannot be left to colour alone, which never
 * carries meaning by itself. A leading sign is text, reads at a glance, and stays correct for the one
 * type whose name implies no direction at all: a reversal.</p>
 */
function signedQuantity(leg: LegDto, { namer }: DrawerRowContext): string {
  const magnitude = leg.asset ? namer.quantity(leg.asset, leg.quantity) : `${leg.quantity}`;

  // U+2212 MINUS SIGN, not a hyphen: it aligns with the digits in a tabular-nums column.
  return `${leg.direction === 'In' ? '+' : '−'}${magnitude}`;
}

/**
 * <p>The server sends a target and an id, never a URL — and the id is the thing to <b>open</b>, which
 * on a collection is the customer rather than the ledger entry the movement came from.</p>
 */
function toLink(link: VaultTransactionLinkDto | null | undefined): DrawerLink | null {
  if (link == null) return null;

  switch (link.target) {
    case 'SaleDocument':
      return { route: ['/sales', link.id], label: link.label };
    case 'VaultTransfer':
      return { route: ['/my-vault/transfers', link.id], label: link.label };
    default:
      return { route: ['/customers', link.id, 'statement'], label: link.label };
  }
}
