/**
 * The fewest letters "Harflerle" asks for — the server's own rule (`TrackedOrderFilterRules.MinimumLetters`): one
 * letter is on nearly every letter necklace.
 */
export const MIN_LETTERS = 2;

/**
 * How many letters a term holds, read the way the server reads it by letters (`OrderSearchText.LettersOf`): marks
 * dropped, digits and everything else left out, nothing beyond the Basic Multilingual Plane. "E-İ M R" is four.
 */
export function letterCount(term: string | null | undefined): number {
  return [...(term ?? '').normalize('NFD')].filter((c) => c.length === 1 && /\p{L}/u.test(c))
    .length;
}
