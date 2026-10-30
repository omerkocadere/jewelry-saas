import type { MetalType } from '@core/api/models';
import { fineMetalUnit, type MetalUnit } from '@shared/money';

/** A has figure, the metal it is has of, and the unit naming that register. */
export interface RegisterFigure {
  readonly value: number;
  readonly metal: MetalType;
  /**
   * The unit the has prints under — never the other register's.
   *
   * <p>Has gümüş never converts into has altın, so every figure on this screen has to say which of the
   * two it is. A bare "gr" would not: a hallmark row already prints the scale weight in grams beside its
   * has, and the two are different quantities. The `fine` pipe writes the figure and this unit's word as
   * one, the same spelling a fiş and a drawer card use.</p>
   */
  readonly unit: MetalUnit;
}

/** Each register's total in one section — what a row's share of that section is measured against. */
export type RegisterTotals = Readonly<Record<MetalType, number | null>>;

/**
 * The colour a register's bar is drawn in: the tender tone that already names the metal on the POS
 * grid, so the gold here is the gold a seller has learned there.
 *
 * <p>A CSS variable rather than a class because MeterGroup takes its colour as a style value — the
 * dashboard's stock-age meter reads the accent tokens the same way.</p>
 */
export const REGISTER_METER_COLOR: Readonly<Record<MetalType, string>> = {
  Gold: 'var(--p-app-tender-gold)',
  Silver: 'var(--p-app-tender-silver)',
};

export function registerFigure(value: number, metal: MetalType): RegisterFigure {
  return { value, metal, unit: fineMetalUnit(metal) };
}

/**
 * The registers a total actually holds, gold first.
 *
 * <p><b>A register at nought is absent, not a nought.</b> A card heading prints its figure with no
 * label — it is read as "what this card adds up to" — so a tenant trading only silver read "0,000 has"
 * over a case full of bracelets, and a drawer holding only cash read the same. Printing the registers
 * held says it right for a gold tenant, a silver tenant and one carrying both, in one rule.</p>
 *
 * <p><b>Withheld is empty too</b> — the shelf's has is <code>null</code> for a reader who may not see
 * what the tenant paid, and a heading that turned that into 0,000 would be the dishonest half of an
 * honest gate.</p>
 */
export function registersHeld(gold: number | null, silver: number | null): RegisterFigure[] {
  const figures: RegisterFigure[] = [];

  if (gold) figures.push(registerFigure(gold, 'Gold'));
  if (silver) figures.push(registerFigure(silver, 'Silver'));

  return figures;
}

/**
 * A section's rows, each given its part of its own register from 0 to 1 — or <code>null</code> where a
 * bar would say nothing.
 *
 * <p><b>Always against its own metal's total.</b> A 925 row measured against the gold total would
 * draw a bar in a unit the bar does not name — the silver-into-gold addition this screen refuses,
 * drawn instead of printed.</p>
 *
 * <p><b>No bar for a metal's only row.</b> It can only ever be full, which says nothing about that row
 * and something false about its neighbours: the one 925 row on a shelf of gold drew edge to edge
 * beside 14 ayar at 56%, and read as the largest holding on the shelf.</p>
 */
export function withShares<T extends { readonly fine: RegisterFigure | null }>(
  rows: readonly T[],
  totals: RegisterTotals,
): (T & { readonly share: number | null })[] {
  const rowsPerMetal = new Map<MetalType, number>();

  for (const { fine } of rows) {
    if (fine) rowsPerMetal.set(fine.metal, (rowsPerMetal.get(fine.metal) ?? 0) + 1);
  }

  return rows.map((row) => {
    const { fine } = row;
    const measured = fine !== null && (rowsPerMetal.get(fine.metal) ?? 0) > 1;
    const total = measured ? totals[fine.metal] : null;

    return { ...row, share: fine && total ? fine.value / total : null };
  });
}
