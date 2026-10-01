import type { HealthStatus } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';

/** How a health status is drawn: its words, its tag colour, its icon. */
export interface HealthStatusDisplay {
  label: string;
  severity: 'success' | 'warn' | 'danger';
  icon: string;
}

/**
 * One drawing for every health status on the platform dashboard — the rate feed's and each server
 * check's — so the two cards cannot say "Degraded" in two different colours.
 */
export function healthStatusDisplay(status: HealthStatus, t: TranslateFn): HealthStatusDisplay {
  switch (status) {
    case 'Healthy':
      return {
        label: t('dashboard.healthHealthy'),
        severity: 'success',
        icon: 'pi pi-check-circle',
      };
    case 'Degraded':
      return {
        label: t('dashboard.healthDegraded'),
        severity: 'warn',
        icon: 'pi pi-exclamation-triangle',
      };
    case 'Unhealthy':
      return {
        label: t('dashboard.healthUnhealthy'),
        severity: 'danger',
        icon: 'pi pi-times-circle',
      };
    default:
      // Exhaustiveness check - TypeScript will error if new status added
      status satisfies never;
      return {
        label: t('dashboard.healthUnknown'),
        severity: 'warn',
        icon: 'pi pi-question-circle',
      };
  }
}
