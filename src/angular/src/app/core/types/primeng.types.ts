/**
 * Base severity values shared by most PrimeNG components
 */
type BaseSeverity = 'primary' | 'success' | 'secondary' | 'info' | 'warn' | 'contrast';

/**
 * PrimeNG severity for Message/Toast components
 * Uses 'error' instead of 'danger'
 * @see https://primeng.org/llms/components/toast.md
 */
export type PrimeNGMessageSeverity = BaseSeverity | 'error';

/**
 * PrimeNG severity for Button/ConfirmDialog components
 * Includes 'primary', 'danger', and 'help' in addition to base severities
 * @see https://primeng.org/llms/components/confirmdialog.md
 */
export type PrimeNGButtonSeverity = BaseSeverity | 'primary' | 'danger' | 'help';

/**
 * PrimeNG severity for Tag component
 * Includes 'danger' in addition to base severities
 * @see https://primeng.org/llms/components/tag.md
 */
export type PrimeNGTagSeverity = BaseSeverity | 'danger';

/**
 * Severity for DecorativeLine component
 * Limited to colors supported by the decorative line gradient
 * Maps to visual severity indicators in dialogs and cards
 */
export type PrimeNGDecorativeLineSeverity = 'error' | 'warn' | 'info' | 'success' | 'help';
