/**
 * The closed set of colours a {@link StatCard}/{@link StatIcon} can show — the app's own
 * `accent-*` and `category-*` tokens from `kuyum-preset.ts`, nothing else. No stat card computes,
 * mixes, or reads a raw palette colour; it only ever picks one of these thirteen names.
 *
 * `accent-*` carries real meaning elsewhere in the app (error/warn/success/...) — use one of those
 * six only when a card actually represents that state (a subscription that's overdue, a count of
 * missing products). For a card that's just one tile in a grid of many with no severity to convey,
 * use a `category-*` name or `neutral` instead, the same rule `kuyum-preset.ts` documents for
 * `category` itself.
 */
export type StatAccent =
  | 'primary'
  | 'error'
  | 'warn'
  | 'info'
  | 'success'
  | 'help'
  | 'teal'
  | 'cyan'
  | 'indigo'
  | 'pink'
  | 'fuchsia'
  | 'lime'
  | 'neutral';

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
  primary: {
    surface: 'bg-accent-primary-surface',
    edge: 'border-accent-primary-surface-edge',
    text: 'text-accent-primary',
    badge: 'bg-accent-primary-surface-edge',
  },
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
  teal: {
    surface: 'bg-category-teal-surface',
    edge: 'border-category-teal-surface-edge',
    text: 'text-category-teal',
    badge: 'bg-category-teal-surface-edge',
  },
  cyan: {
    surface: 'bg-category-cyan-surface',
    edge: 'border-category-cyan-surface-edge',
    text: 'text-category-cyan',
    badge: 'bg-category-cyan-surface-edge',
  },
  indigo: {
    surface: 'bg-category-indigo-surface',
    edge: 'border-category-indigo-surface-edge',
    text: 'text-category-indigo',
    badge: 'bg-category-indigo-surface-edge',
  },
  pink: {
    surface: 'bg-category-pink-surface',
    edge: 'border-category-pink-surface-edge',
    text: 'text-category-pink',
    badge: 'bg-category-pink-surface-edge',
  },
  fuchsia: {
    surface: 'bg-category-fuchsia-surface',
    edge: 'border-category-fuchsia-surface-edge',
    text: 'text-category-fuchsia',
    badge: 'bg-category-fuchsia-surface-edge',
  },
  lime: {
    surface: 'bg-category-lime-surface',
    edge: 'border-category-lime-surface-edge',
    text: 'text-category-lime',
    badge: 'bg-category-lime-surface-edge',
  },
  neutral: {
    surface: 'bg-emphasis',
    edge: 'border-surface',
    text: 'text-muted-color',
    badge: 'bg-surface-200',
  },
};
