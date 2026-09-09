import type { VaultMovementDto, VaultMovementLinkDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { signToneClass } from '@shared/money';
import { kindIcon, ValuableNamer } from '@shared/valuables/valuable';

/**
 * The three has figures a movement can carry — what the drawer gave up, what it got, and the gap.
 *
 * <p><b>Present only when the gap is not zero.</b> A cash tender settled at the market rate produces
 * "0,286 / 0,286 / 0,000" — three figures whose whole content is that nothing happened, printed under
 * every cash row on the screen. On a drawer whose history is mostly cash that is the noise the reader
 * has to look past to find the one row that earned something.</p>
 *
 * <p>The quantity above already says what moved; this block exists to say what it was <i>worth</i>,
 * and a row where the two sides agree has no such answer to give. Cost alone belongs to the position
 * screen, which is where a jeweler goes to ask "kaça mal oldu".</p>
 */
export interface DrawerLedger {
  readonly cost: number;
  readonly value: number;
  readonly profit: number;
  readonly profitTone: string;
}

/** Where a row leads, already spelled as this app's route. */
export interface DrawerLink {
  readonly route: readonly unknown[];
  readonly label: string;
}

/**
 * One line of a drawer's history, with every decision already made.
 *
 * <p>The template renders and decides nothing — the same shape `movement-rows.ts` uses for a fiş, and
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
}

/**
 * Below this a gap is zero as far as anyone reading three decimals is concerned — and the row prints
 * three decimals. Half of the last displayed digit, so nothing that would render as a non-zero figure
 * is ever suppressed.
 */
const NEGLIGIBLE_HAS = 0.0005;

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
    occurredAt: movement.occurredAt,
    link: toLink(movement.link),
    actor: movement.actorFullName || null,
    description: movement.description || null,
    balanceAfter:
      movement.balanceAfter === null || movement.balanceAfter === undefined
        ? null
        : namer.quantity(movement.asset, movement.balanceAfter),
    ledger: toLedger(movement),
  };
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
 * The three has figures, or null where they would say nothing.
 *
 * <p>Null for a reader who may not see cost — the server withholds the pair rather than the screen,
 * so a seller reading the endpoint directly gets the same answer — null while the movement could not
 * be valued, and null when the gap rounds away. See {@link DrawerLedger}.</p>
 */
function toLedger(movement: VaultMovementDto): DrawerLedger | null {
  const { costBasisPureGold: cost, pureGoldValue: value, realizedProfitPureGold: profit } = movement;

  if (cost == null || value == null || profit == null) return null;
  if (Math.abs(profit) < NEGLIGIBLE_HAS) return null;

  return { cost, value, profit, profitTone: signToneClass(profit) };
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
