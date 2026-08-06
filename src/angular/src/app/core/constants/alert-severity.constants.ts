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
   * finds them — it cannot resolve `from-${x}`. Decorative only, so contrast does not apply.
   *
   * Built from the same `accent-*` token as `color`, lightened in the middle by opacity rather than
   * by a numbered palette stop: `.claude/rules/frontend.md` allows a token at an opacity and forbids
   * a raw palette class, and a hardcoded `red-400` would have to be re-tuned by hand every time the
   * ramp behind the token moves. Line and icon now cannot drift apart — they are one colour.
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
    gradient: 'from-accent-error via-accent-error/60 to-accent-error',
  },
  warn: {
    color: 'text-accent-warn',
    icon: 'pi pi-exclamation-circle',
    gradient: 'from-accent-warn via-accent-warn/60 to-accent-warn',
  },
  info: {
    color: 'text-accent-info',
    icon: 'pi pi-info-circle',
    gradient: 'from-accent-info via-accent-info/60 to-accent-info',
  },
  success: {
    color: 'text-accent-success',
    icon: 'pi pi-check-circle',
    gradient: 'from-accent-success via-accent-success/60 to-accent-success',
  },
  help: {
    color: 'text-accent-help',
    icon: 'pi pi-question-circle',
    gradient: 'from-accent-help via-accent-help/60 to-accent-help',
  },
  // Brand gold — this row is "no severity", not a muted warning, so `accent-primary` is deliberate.
  // Its icon stays muted; only the line carries the brand colour.
  default: {
    color: 'text-muted-color',
    icon: 'pi pi-circle',
    gradient: 'from-accent-primary via-accent-primary/60 to-accent-primary',
  },
};

export const alertAppearance = (severity: AlertSeverity | undefined): AlertAppearance =>
  APPEARANCE[severity ?? 'default'];
