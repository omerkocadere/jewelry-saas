import type { TranslateFn } from '@core/i18n';

/**
 * Gold karats stop at 24; everything above is a silver millesimal mark. Mirrors `KaratExtensions`
 * on the server, and deliberately a numeric threshold rather than a lookup in `KARAT_OPTIONS`: a
 * purity the option list has never heard of still has to land on the right side of the line.
 */
const MAX_GOLD_KARAT = 24;

/** Which metal a bare purity number denotes — see {@link MAX_GOLD_KARAT}. */
export function metalOfPurity(purity: number): 'gold' | 'silver' {
  return purity <= MAX_GOLD_KARAT ? 'gold' : 'silver';
}

/**
 * Purity is rendered from the numeric karat, not from a server-supplied string: gold reads as a
 * karat ("14 Ayar" / "14K"), silver as a millesimal mark ("925"), and both follow the active
 * language. The API deliberately sends the bare number — it cannot know the caller's locale, and
 * sending it raw is what lets it be read either way.
 *
 * The caller passes the metal rather than having it derived here, because a caller that already
 * knows which list a row came from (the inventory report splits gold and silver into two arrays)
 * knows it more reliably than any threshold. One that only has the number calls
 * {@link metalOfPurity} first.
 */
export function purityLabel(t: TranslateFn, purity: number, metal: 'gold' | 'silver'): string {
  return t(metal === 'gold' ? 'reports.purityLabelGold' : 'reports.purityLabelSilver', {
    value: purity,
  });
}
