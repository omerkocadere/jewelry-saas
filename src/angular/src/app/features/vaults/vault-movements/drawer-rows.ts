import type { VaultMovementDto, VaultMovementLinkDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { formatFineGrams, isMaterialFineGrams, signToneClass } from '@shared/money';
import { kindIcon, ValuableNamer } from '@shared/valuables/valuable';

/**
 * The three has figures a movement can carry — what the drawer gave up, what it got, and the gap.
 *
 * <p><b>Each one nullable on its own, and that is the point.</b> "0,000" and "could not be valued"
 * are different answers: an expense carries a cost and no value at all, a cash tender at the market
 * rate carries all three and a gap of exactly nothing, and a payout from an unsealed position carries
 * a value and no cost. Collapsing them into one present-or-absent block gave a table the same dash
 * for a break-even row and a row nothing could price.</p>
 *
 * <p>Null as a whole only when the server sent none of the three — there is then nothing to say.</p>
 */
export interface DrawerLedger {
  /**
   * The three has figures, already printed with their unit — or `null` where the drawer could not
   * price the movement, which the reader prints as a dash.
   *
   * <p>Text rather than numbers for the reason {@link DrawerRow.balanceAfter} is: the template had
   * six copies of the same null-check, `| fineGram` and `sale.hasShort` — three on the phone and
   * three on the desk — while every other figure on the row arrived with its decisions already
   * made.</p>
   */
  readonly costText: string | null;
  readonly valueText: string | null;
  readonly profitText: string | null;
  readonly profit: number | null;
  readonly profitTone: string;
  /**
   * Whether the gap is worth spending a line on.
   *
   * <p>A phone has no column to leave empty: printing "Kâr 0,000 Has" under every cash row is the
   * noise a reader has to look past to find the one row that earned something. A table prints it in a
   * cell that costs nothing and says something a dash does not.</p>
   */
  readonly isMaterial: boolean;
}

/** How loudly a movement type reads. See {@link causeSeverity}. */
export type CauseSeverity = 'danger' | 'warn' | 'secondary';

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
  readonly id: number;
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
  /** What the drawer held after this row, or null where the figure would not be trustworthy. */
  readonly balanceAfter: string | null;
  readonly ledger: DrawerLedger | null;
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
  /** For the has figures, which are printed here rather than piped six times in the template. */
  readonly locale: string;
}

/**
 * Cuts an already-ordered list where the day changes.
 *
 * <p>One pass, no sorting. The server orders these newest-first and that order is a correctness
 * constraint rather than a preference — {@link DrawerRow.balanceAfter} is only true read down it — so
 * re-ordering here would quietly break the one column the screen exists for.</p>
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

export function toDrawerRows(
  movements: readonly VaultMovementDto[],
  context: DrawerRowContext,
): DrawerRow[] {
  return movements.map((movement) => toDrawerRow(movement, context));
}

function toDrawerRow(movement: VaultMovementDto, context: DrawerRowContext): DrawerRow {
  const { namer, t } = context;

  return {
    id: movement.id,
    icon: kindIcon(movement.asset.kind),
    label: namer.label(movement.asset),
    quantity: signedQuantity(movement, context),
    // Positive means the drawer holds more, which is good — the ordinary rule. Emphatically NOT
    // `balanceToneClass`: that one colours debts, where a positive number is money owed to the shop
    // and therefore the thing to chase, and it paints an incoming ₺2.000 red.
    quantityTone: signToneClass(movement.quantity),
    cause: t(`vault.movementType.${movement.movementType}`),
    causeSeverity: causeSeverity(movement.movementType),
    occurredAt: movement.occurredAt,
    link: toLink(movement.link),
    actor: movement.actorFullName || null,
    description: movement.description || null,
    balanceAfter:
      movement.balanceAfter === null || movement.balanceAfter === undefined
        ? null
        : namer.quantity(movement.asset, movement.balanceAfter),
    ledger: toLedger(movement, context),
  };
}

/**
 * How loudly a movement type reads, and only two read loudly.
 *
 * <p>A cancellation undid something and a count adjustment means the shelf disagreed with the book:
 * those are the two rows somebody scanning a drawer's history is hunting for. The other eight are
 * ordinary trade and hand-posting, and colouring them would put a second colour vocabulary next to
 * the amount's own green and red — where green already means "the drawer holds more" and would then
 * also mean "this was a sale".</p>
 */
function causeSeverity(type: VaultMovementDto['movementType']): CauseSeverity {
  switch (type) {
    case 'Reversal':
      return 'danger';
    case 'CountAdjustment':
      return 'warn';
    default:
      return 'secondary';
  }
}

/**
 * The quantity with an explicit sign: `+5 adet`, `−12.400,00 ₺`.
 *
 * <p>A sign rather than a word beside it. Direction is already what most movement types mean — a
 * row labelled "çıkan" and signed "−" says it twice — but it cannot be left to colour alone, which
 * never carries meaning by itself. A leading sign is text, reads at a glance, and stays correct for
 * the one type whose name implies no direction at all: a count adjustment.</p>
 */
function signedQuantity(movement: VaultMovementDto, { namer }: DrawerRowContext): string {
  const magnitude = namer.quantity(movement.asset, Math.abs(movement.quantity));

  // U+2212 MINUS SIGN, not a hyphen: it aligns with the digits in a tabular-nums column.
  return `${movement.quantity > 0 ? '+' : '−'}${magnitude}`;
}

/**
 * Whatever of the three the server sent, or null when it sent none of them.
 *
 * <p>A seller gets null for cost and gain whatever the movement did — the server withholds them
 * rather than the screen, so reading the endpoint directly gives the same answer. Everything else is
 * carried through as it arrived; deciding a figure is not worth showing is the reader's layout's
 * job, not this mapper's. See {@link DrawerLedger}.</p>
 */
function toLedger(
  movement: VaultMovementDto,
  { t, locale }: DrawerRowContext,
): DrawerLedger | null {
  const {
    costBasisPureGold: cost,
    pureGoldValue: value,
    realizedProfitPureGold: profit,
  } = movement;

  if (cost == null && value == null && profit == null) return null;

  const has = t('sale.hasShort');
  const printed = (figure: number | null | undefined, absolute = false) =>
    figure == null
      ? null
      : `${formatFineGrams(absolute ? Math.abs(figure) : figure, locale)} ${has}`;

  return {
    costText: printed(cost),
    valueText: printed(value),
    // A real zero is printed. "0,000" says the row broke even; the dash says nothing could price it,
    // and the two used to look identical here.
    profitText: printed(profit, true),
    profit: profit ?? null,
    profitTone: signToneClass(profit ?? 0),
    isMaterial: isMaterialFineGrams(profit),
  };
}

/**
 * <p>The server sends a target and an id, never a URL — and the id is the thing to <b>open</b>, which
 * on a collection is the customer rather than the ledger entry the movement came from.</p>
 */
function toLink(link: VaultMovementLinkDto | null | undefined): DrawerLink | null {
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
