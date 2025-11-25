/**
 * Base severity values shared by all PrimeNG components
 */
type BaseSeverity = 'success' | 'secondary' | 'info' | 'warn' | 'contrast';

/**
 * PrimeNG severity for Tag/Badge components
 * Extracted from PrimeNG's official type definitions (Tag component)
 */
export type PrimeNGTagSeverity = BaseSeverity | 'danger';

/**
 * PrimeNG severity for Message/Toast components
 * Extracted from PrimeNG's official type definitions (Message component)
 */
export type PrimeNGMessageSeverity = BaseSeverity | 'error';
