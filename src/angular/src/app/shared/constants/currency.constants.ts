import { DisplayCurrency } from '@core/api/api-client';

/**
 * Single source of truth for the supported display-currency picker options.
 * Add new currencies here, not in components.
 */
export const CURRENCY_OPTIONS: { label: string; value: DisplayCurrency }[] = [
  { label: '₺ TRY', value: 'TRY' },
  { label: '$ USD', value: 'USD' },
  { label: '€ EUR', value: 'EUR' },
];
