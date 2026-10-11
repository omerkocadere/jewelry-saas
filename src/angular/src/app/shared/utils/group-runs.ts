/**
 * Cuts an already-ordered list into its runs: each stretch of neighbours that share a key.
 *
 * <p><b>One pass, and no sorting.</b> The order is the caller's — the one the reader asked the
 * server for, or the one the caller has just sorted into — and re-ordering here would undo it. So a
 * key that comes back after another has had its turn opens a second run rather than rejoining its
 * first: rows under their day, in either direction the list was sorted.</p>
 *
 * <p>Keys are compared with `===`, so a key is a string, a number or anything else that is the
 * same value when it means the same thing.</p>
 */
export function groupRuns<T, K>(rows: readonly T[], keyOf: (row: T) => K): { key: K; rows: T[] }[] {
  const runs: { key: K; rows: T[] }[] = [];

  for (const row of rows) {
    const key = keyOf(row);
    const open = runs.at(-1);

    if (open !== undefined && open.key === key) open.rows.push(row);
    else runs.push({ key, rows: [row] });
  }

  return runs;
}
