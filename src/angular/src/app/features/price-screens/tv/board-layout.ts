/**
 * A board's height, counted in its own type: every line is `ROW_EM` tall (`.tv-row`'s line-height) and
 * every section leaves `GAP_EM` under itself (`.tv-group`'s padding). Kept beside the stylesheet's own
 * figures, so the sum the type is sized by is the height the columns really take.
 */
const ROW_EM = 1.5;
const GAP_EM = 0.5;

/**
 * What one column needs across, in ems: an ~8em name and two nine-character figures with their gaps
 * (`.tv-row`), and the gap between two columns (`.tv-columns`).
 */
const COLUMN_EM = 20.5;
const COLUMN_GAP_EM = 3;

/** What the layout reads of a section: how many rows it has. */
interface Section {
  readonly rows: readonly unknown[];
}

/** How a board is laid out, and what the stylesheet sizes its type by. */
export interface BoardLayout<S extends Section> {
  /** Each column's sections, top to bottom. */
  readonly columns: readonly (readonly S[])[];
  /** The taller column's height in ems — what the height left for the prices is divided by. */
  readonly ems: number;
  /** The taller column's lines, each with a 1px rule under it that no em count includes. */
  readonly rules: number;
  /** Every column's width in ems, and the gaps between them — what the width is divided by. */
  readonly span: number;
}

function sectionEms(section: Section): number {
  return (section.rows.length + 1) * ROW_EM + GAP_EM;
}

function heightOf(column: readonly Section[]): number {
  return column.reduce((sum, section) => sum + sectionEms(section), 0);
}

function linesOf(column: readonly Section[]): number {
  return column.reduce((sum, section) => sum + section.rows.length + 1, 0);
}

/**
 * Two columns whose taller one is as short as it can be, with every section kept whole.
 *
 * <p><b>Any sections may share a column, not only neighbours.</b> A board is mostly its coins: thirteen
 * lines of sarrafiye against five of gold, two of silver and three of notes. Kept in order, the best cut
 * leaves one column three times the other; the short sections together against the long one are two
 * columns of nearly one height, and the type grows to fill them.</p>
 *
 * <p>Within a column the sections keep the board's order, and the column holding the first section — gold,
 * which a customer looks for first — is the left one. Ties go to the more even pair.</p>
 */
function balance<S extends Section>(sections: readonly S[]): (readonly S[])[] {
  let best: { left: S[]; right: S[]; tallest: number; skew: number } | null = null;

  // Every way to share the sections between two columns, first section always on the left.
  for (let mask = 1; mask < 1 << sections.length; mask += 2) {
    const left = sections.filter((_, index) => mask & (1 << index));
    const right = sections.filter((_, index) => !(mask & (1 << index)));
    if (right.length === 0) continue;

    const [l, r] = [heightOf(left), heightOf(right)];
    const tallest = Math.max(l, r);
    const skew = Math.abs(l - r);

    if (!best || tallest < best.tallest || (tallest === best.tallest && skew < best.skew)) {
      best = { left, right, tallest, skew };
    }
  }

  return best ? [best.left, best.right] : [sections];
}

/**
 * The columns a board is drawn in, and the three figures its type is sized by.
 *
 * <p>One column down a portrait screen, or when there is a single section to show; otherwise two,
 * balanced by {@link balance}.</p>
 */
export function boardLayout<S extends Section>(
  sections: readonly S[],
  portrait: boolean,
): BoardLayout<S> {
  const columns = portrait || sections.length < 2 ? [sections] : balance(sections);
  const tallest = columns.reduce((a, b) => (heightOf(b) > heightOf(a) ? b : a));

  return {
    columns,
    // Never sized for fewer than four lines, so a board of one row reads large but not as a poster.
    ems: Math.max(heightOf(tallest), 4 * ROW_EM),
    rules: linesOf(tallest),
    span: columns.length * COLUMN_EM + (columns.length - 1) * COLUMN_GAP_EM,
  };
}
