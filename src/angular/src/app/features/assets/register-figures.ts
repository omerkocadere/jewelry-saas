import type { MetalType } from '@core/api/models';

/** A has figure and the unit word naming the register it belongs to. */
export interface RegisterFigure {
  readonly value: number;
  readonly unitKey: string;
}

/**
 * The unit a register's has prints under — never the other's.
 *
 * <p>Has gümüş never converts into has altın, so every figure on this screen has to say which of the
 * two it is. A bare "gr" would not: a hallmark row already prints the scale weight in grams beside its
 * has, and the two are different quantities.</p>
 */
export function registerUnitKey(metal: MetalType): string {
  return metal === 'Gold' ? 'fineUnit.PureGoldGram' : 'fineUnit.PureSilverGram';
}

/**
 * The registers a total actually holds, gold first.
 *
 * <p><b>A register at nought is absent, not a nought.</b> A card heading prints its figure with no
 * label — it is read as "what this card adds up to" — so a shop trading only silver read "0,000 has"
 * over a case full of bracelets, and a drawer holding only cash read the same. Both are answers to a
 * question about gold that nobody asked. Printing the registers held says it right for a gold shop, a
 * silver shop and one carrying both, in one rule.</p>
 *
 * <p><b>Withheld is empty too</b> — the shelf's has is <code>null</code> for a reader who may not see
 * what the shop paid, and a heading that turned that into 0,000 would be the dishonest half of an
 * honest gate.</p>
 */
export function registersHeld(gold: number | null, silver: number | null): RegisterFigure[] {
  const figures: RegisterFigure[] = [];

  if (gold) figures.push({ value: gold, unitKey: registerUnitKey('Gold') });
  if (silver) figures.push({ value: silver, unitKey: registerUnitKey('Silver') });

  return figures;
}
