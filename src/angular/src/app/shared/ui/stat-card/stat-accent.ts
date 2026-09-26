/**
 * The closed set of colours a {@link StatCard}/{@link StatIcon} can show — the app's own `accent-*`
 * tokens from `kuyum-preset.ts`, and `neutral`. No stat card computes, mixes, or reads a raw palette
 * colour; it only ever picks one of these six names.
 *
 * **The colour is a verdict** (see `MetricTile`): a card is coloured by what its reading says — a
 * subscription that's overdue, a count of missing products, a day that sold more — and `info` or
 * `neutral` where it says nothing. Never a way to tell two tiles apart; the title does that.
 */
export type StatAccent = 'error' | 'warn' | 'info' | 'success' | 'help' | 'neutral';

export interface StatAccentClasses {
  /** Tinted fill — the card body. Pale, near-opaque in light mode: a wash, not a shape. */
  surface: string;
  /** The border that pairs with `surface`. */
  edge: string;
  /** Solid stop — title, value, breakdown labels: the text that should read in the card's colour. */
  text: string;
  /** The icon badge's own fill — `edge`'s stop as a background, not `surface`'s: the badge has to
   * read as a distinct shape against the card, and `surface` is the same wash the card itself
   * already sits on. */
  badge: string;
}

/**
 * Every class below is a full, literal string — Tailwind's scanner matches source text, not
 * evaluated output, so a template-built `` `bg-accent-${name}-surface` `` would never be found and
 * would silently ship with no styles at all.
 */
export const STAT_ACCENT_CLASSES: Record<StatAccent, StatAccentClasses> = {
  error: {
    surface: 'bg-accent-error-surface',
    edge: 'border-accent-error-surface-edge',
    text: 'text-accent-error',
    badge: 'bg-accent-error-surface-edge',
  },
  warn: {
    surface: 'bg-accent-warn-surface',
    edge: 'border-accent-warn-surface-edge',
    text: 'text-accent-warn',
    badge: 'bg-accent-warn-surface-edge',
  },
  info: {
    surface: 'bg-accent-info-surface',
    edge: 'border-accent-info-surface-edge',
    text: 'text-accent-info',
    badge: 'bg-accent-info-surface-edge',
  },
  success: {
    surface: 'bg-accent-success-surface',
    edge: 'border-accent-success-surface-edge',
    text: 'text-accent-success',
    badge: 'bg-accent-success-surface-edge',
  },
  help: {
    surface: 'bg-accent-help-surface',
    edge: 'border-accent-help-surface-edge',
    text: 'text-accent-help',
    badge: 'bg-accent-help-surface-edge',
  },
  neutral: {
    surface: 'bg-emphasis',
    edge: 'border-surface',
    text: 'text-muted-color',
    badge: 'bg-surface-200',
  },
};
