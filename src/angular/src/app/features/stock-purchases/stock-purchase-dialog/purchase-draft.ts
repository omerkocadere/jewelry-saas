import type { Karat, RecordStockPurchaseCommand } from '@core/api/models';
import { labourRateOf, type LabourUnit } from '../labour';
import type { PreviewLine } from './purchase-preview';

/** The most lines one purchase carries — `RecordStockPurchaseCommandValidator.MaxLines`. */
export const MAX_LINES = 50;

/**
 * One line while it is being typed.
 *
 * <p>Every member is spelled as the command spells it. `submitToApi` finds a refused field by the
 * server's own path — `lines[0].labourRate` — so a box named anything else would send its message to
 * the foot of the form instead of under itself.</p>
 */
export interface PurchaseLineDraft {
  /** The hallmark. Unset on the first line until somebody picks it — see {@link lineAfter}. */
  purity: Karat | null;
  grams: number | null;
  /**
   * Labour for one gram **as typed**: whole milyem, or money. The command's field of the same name
   * is {@link labourRateOf} of this — 40 here, 0,040 there — the way a product's `workmanship` is one
   * name on both sides of the same scaling.
   */
  labourRate: number | null;
  labourUnit: LabourUnit;
  pieceCount: number | null;
  description: string;
}

/** A purchase while it is being typed — the dialog's form model. */
export interface PurchaseDraft {
  counterpartyId: number | null;
  vaultId: number | null;
  /** The day the goods were taken over, or `null` for now. */
  occurredAt: Date | null;
  notes: string;
  lines: PurchaseLineDraft[];
}

/**
 * A new line, starting on the hallmark and the labour unit of the one before it: a delivery is
 * usually one of each, and the weight and the rate are what change from line to line.
 *
 * <p>The very first line has no hallmark at all. A default would be right most days and wrong
 * invisibly — 14 ayar booked as 22 is 331 milyem of has a gram the tenant does not owe — so the first
 * one is picked, and only then carried down.</p>
 *
 * <p><b>Built field by field, never spread from `previous`.</b> Signal Forms writes a tracking
 * symbol onto each array item to follow it through a reorder, and a spread copies symbols too: the
 * new line would be the old one's twin, sharing its field state and its place in the `@for`.</p>
 */
export function lineAfter(previous?: PurchaseLineDraft): PurchaseLineDraft {
  return {
    purity: previous?.purity ?? null,
    grams: null,
    labourRate: null,
    labourUnit: previous?.labourUnit ?? 'PureGoldGram',
    pieceCount: null,
    description: '',
  };
}

/** An empty purchase with its one empty line, in the drawer the dialog starts on. */
export function freshDraft(vaultId: number | null): PurchaseDraft {
  return { counterpartyId: null, vaultId, occurredAt: null, notes: '', lines: [lineAfter()] };
}

/** A typed line as the arithmetic reads it — the same rate {@link toCommand} sends. */
export function previewLineOf(line: PurchaseLineDraft): PreviewLine {
  return {
    purity: line.purity,
    grams: line.grams,
    labourRate: labourRateOf(line.labourRate, line.labourUnit),
    labourUnit: line.labourUnit,
  };
}

/**
 * The instant a picked day is recorded at: that day, at the clock time it is being entered.
 *
 * <p>A date picker hands back local midnight, and midnight is the wrong instant twice over. It puts
 * the delivery ahead of everything else the drawer did that day; and at UTC+3 it is 21:00 the day
 * before in UTC, which is the day the list's own date filter would then file it under. The hour of
 * entry keeps a delivery typed in the next morning on the day that was picked, in both clocks.</p>
 *
 * <p>No day picked is `null`, which the server reads as now.</p>
 */
export function occurredAtOf(day: Date | null, now: Date): string | null {
  if (day === null) return null;

  return new Date(
    day.getFullYear(),
    day.getMonth(),
    day.getDate(),
    now.getHours(),
    now.getMinutes(),
    now.getSeconds(),
  ).toISOString();
}

/**
 * The command a valid draft sends: what was typed and nothing worked out from it — the has and the
 * labour of each line are the server's to compute.
 *
 * <p>Called from the submit action, after `submit()` has touched the tree and found it valid, which
 * is what the non-null assertions lean on. An emptied text box clears the column rather than storing
 * an empty string.</p>
 */
export function toCommand(draft: PurchaseDraft, now: Date): RecordStockPurchaseCommand {
  return {
    counterpartyId: draft.counterpartyId!,
    vaultId: draft.vaultId!,
    occurredAt: occurredAtOf(draft.occurredAt, now),
    notes: draft.notes.trim() || null,
    lines: draft.lines.map((line) => ({
      purity: line.purity!,
      grams: line.grams!,
      labourRate: labourRateOf(line.labourRate, line.labourUnit)!,
      labourUnit: line.labourUnit,
      pieceCount: line.pieceCount,
      description: line.description.trim() || null,
    })),
  };
}
