import type { TagSeverity } from 'primeng/tag';

/**
 * The palette a tenant may put on its own customer labels.
 *
 * <p>Design-system severity names, not hex — which is what `CounterpartyTagDto.Color` has always
 * documented itself as holding. A stored <c>#ffdd00</c> is legible in one theme and invisible in the
 * other; a severity is resolved by the theme at paint time and stays readable in both.</p>
 *
 * <p>Typed from PrimeNG's own `TagSeverity` rather than a hand-written union, so a value it drops in
 * a future major fails the build here instead of silently rendering as an unstyled chip. The list
 * itself is ours: it is deliberately every severity except the unnamed default, which is the theme's
 * primary colour and reads as "selected" rather than as a category.</p>
 */
export const TAG_SEVERITIES: readonly TagSeverity[] = [
  'secondary',
  'success',
  'info',
  'warn',
  'danger',
  'contrast',
] as const;

const KNOWN = new Set<string>(TAG_SEVERITIES);

/**
 * The severity to draw a tag chip in.
 *
 * <p>Falls back to `secondary` for null and for anything unrecognised — a colour written before this
 * list existed, or by hand. An unknown name must render as a plain chip, never as no chip at all.</p>
 */
export function tagSeverity(color: string | null | undefined): TagSeverity {
  return color && KNOWN.has(color) ? (color as TagSeverity) : 'secondary';
}
