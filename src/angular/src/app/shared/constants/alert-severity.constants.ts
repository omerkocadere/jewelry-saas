/**
 * The severities an alert surface can carry — the global dialog, the confirm dialog, the decorative
 * accent line. Deliberately not a PrimeNG union: no PrimeNG type carries both `help` and `error`,
 * and both are in use here.
 */
export type AlertSeverity = 'error' | 'warn' | 'info' | 'success' | 'help';

interface AlertAppearance {
  /**
   * Icon colour. An `accent-*` token, not a numbered stop: a numbered stop is a fixed tone and can
   * only suit one scheme — `yellow-500` sat here and measured 1.75:1 in light mode. The token holds
   * the correct stop for each scheme, chosen once in `kuyum-preset.ts`.
   */
  readonly color: string;
  readonly icon: string;
  /**
   * Gradient stops for the accent line, written as whole static class strings so Tailwind's scanner
   * finds them — it cannot resolve `from-${x}-600`. Decorative only, so contrast doesn't apply; the
   * stops mirror the ramp behind each `accent-*` token so the line and the icon read as one colour.
   */
  readonly gradient: string;
}

/**
 * One table, so a new severity is one row rather than three edits across two files. `default` is the
 * "no severity given" row — every other key is in the union, so there is nothing else to fall back
 * from.
 *
 * Lives in `constants/` rather than `types/` because it is a runtime lookup: keeping it in the types
 * barrel made `import type { … } from '@shared/types'` un-erasable and pulled this table into every
 * consumer's chunk.
 */
const APPEARANCE: Record<AlertSeverity | 'default', AlertAppearance> = {
  error: {
    color: 'text-accent-error',
    icon: 'pi pi-times-circle',
    gradient: 'from-red-600 via-red-400 to-red-600',
  },
  // Orange, not yellow: `accent-warn` is `light-dark({orange.600}, {orange.400})`, and the line sits
  // directly above the icon that token colours.
  warn: {
    color: 'text-accent-warn',
    icon: 'pi pi-exclamation-circle',
    gradient: 'from-orange-600 via-orange-400 to-orange-600',
  },
  info: {
    color: 'text-accent-info',
    icon: 'pi pi-info-circle',
    gradient: 'from-blue-600 via-blue-400 to-blue-600',
  },
  success: {
    color: 'text-accent-success',
    icon: 'pi pi-check-circle',
    gradient: 'from-green-600 via-green-400 to-green-600',
  },
  help: {
    color: 'text-accent-help',
    icon: 'pi pi-question-circle',
    gradient: 'from-purple-600 via-purple-400 to-purple-600',
  },
  // Brand gold — this row is "no severity", not a muted warning, so amber/yellow is deliberate.
  default: {
    color: 'text-muted-color',
    icon: 'pi pi-circle',
    gradient: 'from-amber-600 via-yellow-400 to-amber-600',
  },
};

export const alertAppearance = (severity: AlertSeverity | undefined): AlertAppearance =>
  APPEARANCE[severity ?? 'default'];
