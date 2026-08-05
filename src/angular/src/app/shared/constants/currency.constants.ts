import type { DisplayCurrency } from '@core/api/models';
import type { FlagOption } from '@shared/types';

/**
 * Single source of truth for the supported display-currency picker options.
 * Add new currencies here, not in components.
 *
 * The euro carries the EU flag, not a member state's: it borrowed `de` while the asset set had no
 * `eu`, which labelled the currency as Germany's on the one screen that also shows `de` for the
 * German *language*.
 */
export const CURRENCY_OPTIONS: FlagOption<DisplayCurrency>[] = [
  { label: '₺ TRY', value: 'TRY', flagCode: 'tr' },
  { label: '$ USD', value: 'USD', flagCode: 'us' },
  { label: '€ EUR', value: 'EUR', flagCode: 'eu' },
];
