import type { AccessLevel, BillingCycle, PlanInfoDto, SubscriptionStatus } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';
import { TagSeverity } from 'primeng/types/tag';

/**
 * Subscription Utilities - Central helper functions for subscription-related UI
 *
 * Modern SaaS pattern: Single source of truth for display logic.
 * Used across: TenantSubscription, SubscriptionManagement, Payment components.
 *
 * MODERN PATTERN: Single display functions return both label + severity
 * (avoids duplicate switch-case, better performance, easier maintenance)
 */

// ==================== DISPLAY TYPES ====================

export interface SubscriptionDisplay {
  label: string;
  severity: TagSeverity;
}

// ==================== STATUS HELPERS (Modern Pattern) ====================

/**
 * Get complete status display info (label + severity) in ONE call
 * MODERN: Replaces separate getLabel() + getSeverity() calls
 */
export function getSubscriptionStatusDisplay(
  t: TranslateFn,
  status?: SubscriptionStatus | null,
): SubscriptionDisplay {
  switch (status) {
    case 'Active':
      return { label: t('subscription.status.active'), severity: 'success' };
    case 'Overdue':
      return { label: t('subscription.status.overdue'), severity: 'warn' };
    case 'Suspended':
      return { label: t('subscription.status.suspended'), severity: 'danger' };
    case 'Inactive':
      return { label: t('subscription.status.inactive'), severity: 'danger' };
    default:
      return { label: t('subscription.status.unknown'), severity: 'secondary' };
  }
}

// ==================== PLAN HELPERS ====================

/**
 * Get a localized display label + severity for a subscription plan.
 *
 * Plans are dynamic (DB-managed entities) — severity is no longer tied to
 * specific plan names. We return a neutral severity by default and let the
 * caller override if needed for highlighting.
 */
export function getPlanDisplay(t: TranslateFn, plan?: PlanInfoDto | null): SubscriptionDisplay {
  if (!plan) {
    return { label: t('subscription.plan.unspecified'), severity: 'secondary' };
  }
  return { label: plan.planName, severity: 'info' };
}

/** Convenience: just the plan name, falling back to a localized placeholder. */
export function getPlanLabel(t: TranslateFn, plan?: PlanInfoDto | null): string {
  return plan?.planName ?? t('subscription.plan.unspecified');
}

// ==================== ACCESS LEVEL HELPERS (Modern Pattern) ====================

/**
 * Get complete access level display info (label + severity) in ONE call
 * MODERN: Single source of truth for access level UI display
 */
export function getAccessLevelDisplay(
  t: TranslateFn,
  accessLevel?: AccessLevel | null,
): SubscriptionDisplay {
  switch (accessLevel) {
    case 'Full':
      return { label: t('subscription.access.full'), severity: 'success' };
    case 'ReadOnly':
      return { label: t('subscription.access.readOnly'), severity: 'warn' };
    case 'PaymentOnly':
      return { label: t('subscription.access.paymentOnly'), severity: 'danger' };
    default:
      return { label: t('subscription.access.unknown'), severity: 'secondary' };
  }
}

// ==================== BILLING CYCLE HELPERS ====================

/**
 * Get localized label for billing cycle
 */
export function getBillingCycleLabel(t: TranslateFn, cycle?: BillingCycle | null): string {
  switch (cycle) {
    case 'Monthly':
      return t('subscription.billing.monthly');
    case 'Yearly':
      return t('subscription.billing.yearly');
    default:
      return t('subscription.billing.unknown');
  }
}

/** Localized Monthly/Yearly options for a billing-cycle dropdown. */
export function getBillingCycleOptions(t: TranslateFn): { label: string; value: BillingCycle }[] {
  return [
    { label: getBillingCycleLabel(t, 'Monthly'), value: 'Monthly' },
    { label: getBillingCycleLabel(t, 'Yearly'), value: 'Yearly' },
  ];
}

// ==================== PAYMENT METHOD HELPERS ====================

/**
 * Get localized label for payment method
 */
export function getPaymentMethodLabel(t: TranslateFn, method?: string): string {
  switch (method) {
    case 'Manual':
      return t('subscription.paymentMethod.manual');
    case 'BankTransfer':
      return t('subscription.paymentMethod.bankTransfer');
    case 'CreditCard':
      return t('subscription.paymentMethod.creditCard');
    default:
      return t('subscription.paymentMethod.unknown');
  }
}

// ==================== DAYS UNTIL EXPIRY HELPERS ====================

export interface DaysUntilExpiryDisplay {
  label: string;
  severity: TagSeverity;
}

/**
 * Get complete days until expiry display info (label + severity) in ONE call
 * MODERN: Replaces separate getLabel() + getSeverity() calls
 */
export function getDaysUntilExpiryDisplay(
  t: TranslateFn,
  days?: number | null,
): DaysUntilExpiryDisplay {
  if (days === undefined || days === null) {
    return { label: '', severity: 'success' };
  }

  // No "expired" case: both callers pass the snapshot's daysRemaining, which is always >= 0 (or null,
  // handled above) — so a non-positive value just means the current status ends today.
  const label =
    days > 0 ? t('subscription.days.remaining', { days }) : t('subscription.days.expiresToday');

  // Severity logic from TenantSubscription.getDaysSeverity
  let severity: TagSeverity;
  if (days <= 5) {
    severity = 'danger';
  } else if (days <= 15) {
    severity = 'warn';
  } else {
    severity = 'success';
  }

  return { label, severity };
}

// ==================== CREDIT LOT HELPERS ====================

/**
 * A lot within this many days of expiring counts as "soon" — shared so the Overview summary and the
 * AI+ breakdown cannot disagree about what the word means. A lot flagged as expiring on one screen
 * and shown as fine on the other teaches the reader to trust neither, which is worse than showing no
 * warning at all.
 */
export const CREDIT_LOT_EXPIRING_SOON_DAYS = 30;

/** Days from now until a credit lot expires. Negative once it already has. */
export function creditLotDaysLeft(expiresAt: string): number {
  return (new Date(expiresAt).getTime() - Date.now()) / (1000 * 60 * 60 * 24);
}

/** The one comparison behind {@link CREDIT_LOT_EXPIRING_SOON_DAYS} — both call sites go through this
 *  instead of repeating the `<=`, so a boundary change (e.g. to `<`) can't land in one and not the other. */
export function isLotExpiringSoon(expiresAt: string): boolean {
  return creditLotDaysLeft(expiresAt) <= CREDIT_LOT_EXPIRING_SOON_DAYS;
}

/** Colour class for a credit lot, by how close it is to expiring. */
export function creditLotTone(expiresAt: string): string {
  return isLotExpiringSoon(expiresAt) ? 'text-accent-warn' : 'text-muted-color';
}

/**
 * The lot that expires first — the only lot a jeweler can still act on, and so the only one the
 * Overview summary quotes. Null when the wallet holds none.
 *
 * Trusts the server's order rather than re-sorting: the API returns lots already ordered soonest-
 * expiring first (`ActiveLots`, see credit-wallet.ts), so the first element already is the answer.
 */
export function nextExpiringLot<T extends { expiresAt: string }>(lots: readonly T[]): T | null {
  return lots[0] ?? null;
}
