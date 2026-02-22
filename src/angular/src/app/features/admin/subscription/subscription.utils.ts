import {
  AccessLevel,
  BillingCycle,
  SubscriptionPlan,
  SubscriptionStatus,
} from '@core/api/api-client';
import { PrimeNGTagSeverity } from '@shared/types/primeng.types';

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
  severity: PrimeNGTagSeverity;
}

// ==================== STATUS HELPERS (Modern Pattern) ====================

/**
 * Get complete status display info (label + severity) in ONE call
 * MODERN: Replaces separate getLabel() + getSeverity() calls
 */
export function getSubscriptionStatusDisplay(
  status?: SubscriptionStatus | null,
): SubscriptionDisplay {
  switch (status) {
    case 'Active':
      return { label: 'Aktif', severity: 'success' };
    case 'Overdue':
      return { label: 'Gecikmiş', severity: 'warn' };
    case 'Suspended':
      return { label: 'Askıya Alınmış', severity: 'danger' };
    case 'Inactive':
      return { label: 'Pasif', severity: 'danger' };
    default:
      return { label: 'Bilinmeyen', severity: 'secondary' };
  }
}

// ==================== PLAN HELPERS (Modern Pattern) ====================

/**
 * Get complete plan display info (label + severity) in ONE call
 * MODERN: Replaces separate getLabel() + getSeverity() calls
 */
export function getSubscriptionPlanDisplay(plan?: SubscriptionPlan | null): SubscriptionDisplay {
  switch (plan) {
    case 'Basic':
      return { label: 'Temel', severity: 'secondary' };
    case 'Pro':
      return { label: 'Profesyonel', severity: 'info' };
    case 'Enterprise':
      return { label: 'Kurumsal', severity: 'success' };
    default:
      return { label: 'Belirtilmemiş', severity: 'secondary' };
  }
}

// ==================== ACCESS LEVEL HELPERS (Modern Pattern) ====================

/**
 * Get complete access level display info (label + severity) in ONE call
 * MODERN: Single source of truth for access level UI display
 */
export function getAccessLevelDisplay(accessLevel?: AccessLevel | null): SubscriptionDisplay {
  switch (accessLevel) {
    case 'Full':
      return { label: 'Tam Erişim', severity: 'success' };
    case 'ReadOnly':
      return { label: 'Salt Okunur', severity: 'warn' };
    case 'PaymentOnly':
      return { label: 'Sadece Ödeme', severity: 'danger' };
    default:
      return { label: 'Bilinmeyen', severity: 'secondary' };
  }
}

// ==================== BILLING CYCLE HELPERS ====================

/**
 * Get localized Turkish label for billing cycle
 */
export function getBillingCycleLabel(cycle?: BillingCycle | null): string {
  switch (cycle) {
    case 'Monthly':
      return 'Aylık';
    case 'Yearly':
      return 'Yıllık';
    default:
      return 'Bilinmeyen';
  }
}

// ==================== PAYMENT METHOD HELPERS ====================

/**
 * Get localized Turkish label for payment method
 */
export function getPaymentMethodLabel(method?: string): string {
  switch (method) {
    case 'Manual':
      return 'Manuel Giriş';
    case 'BankTransfer':
      return 'Banka Havalesi';
    case 'CreditCard':
      return 'Kredi Kartı';
    default:
      return 'Bilinmeyen';
  }
}

// ==================== DAYS UNTIL EXPIRY HELPERS ====================

export interface DaysUntilExpiryDisplay {
  label: string;
  severity: PrimeNGTagSeverity;
}

/**
 * Get complete days until expiry display info (label + severity) in ONE call
 * MODERN: Replaces separate getLabel() + getSeverity() calls
 */
export function getDaysUntilExpiryDisplay(days?: number | null): DaysUntilExpiryDisplay {
  if (days === undefined || days === null) {
    return { label: '', severity: 'success' };
  }

  let label: string;
  if (days > 0) {
    label = `${days} gün kaldı`;
  } else if (days === 0) {
    label = 'Bugün sona eriyor';
  } else {
    label = `${Math.abs(days)} gün önce sona erdi`;
  }

  // Severity logic from TenantSubscription.getDaysSeverity
  let severity: PrimeNGTagSeverity;
  if (days <= 5) {
    severity = 'danger';
  } else if (days <= 15) {
    severity = 'warn';
  } else {
    severity = 'success';
  }

  return { label, severity };
}
