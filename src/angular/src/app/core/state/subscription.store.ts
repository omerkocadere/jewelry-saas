import { Injectable, computed, signal } from '@angular/core';
import { AccessLevel, SubscriptionStatus } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { PrimeNGBadgeSeverity, PrimeNGMessageSeverity } from '@shared/types/primeng.types';

/**
 * Subscription Store - Centralized state management for subscription status
 *
 * This store tracks the user's subscription status and computes derived states
 * for UI elements like banners, read-only modes, and access restrictions.
 */
@Injectable({
  providedIn: 'root',
})
export class SubscriptionStore {
  // Private writable signals (state)
  // Default to 'Active' as a temporary placeholder/loading state until the real
  // subscription status is loaded from the backend. This avoids a separate
  // "Unknown" state in the UI but means that, if the backend call fails or is
  // delayed, the UI may incorrectly appear as if the subscription is active.
  // If stricter correctness is required, introduce an explicit 'Unknown' or null
  // status instead of assuming 'Active'.
  readonly #status = signal<SubscriptionStatus>('Active');
  readonly #accessLevel = signal<AccessLevel>('Full');
  // Days remaining until status changes (meaning depends on status: Active=period end, Overdue=grace end, Suspended=suspension end)
  readonly #daysRemaining = signal<number | null>(null);
  readonly #isTrial = signal(false);
  readonly #t = injectT();

  // Computed signals (derived state)
  readonly isReadOnly = computed(() => this.#accessLevel() === 'ReadOnly');
  readonly isPaymentOnly = computed(() => this.#accessLevel() === 'PaymentOnly');
  readonly canEdit = computed(() => this.#accessLevel() === 'Full');

  /**
   * Show payment banner in three phases:
   * 1. Active + ≤5 days until expiry (pre-expiry warning)
   * 2. Overdue (grace period - subscription expired but still have access)
   * 3. Suspended (grace period expired - read-only access)
   */
  readonly showPaymentBanner = computed(() => {
    return this.#status() === 'Suspended';
  });

  readonly showNotification = computed(() => {
    const status = this.#status();
    const days = this.#daysRemaining();

    // Show banner if:
    // 1. Active + ≤5 days remaining (pre-expiry warning)
    // 2. Overdue (grace period)
    // 3. Suspended (read-only mode)
    return (
      (status === 'Active' && days !== null && days <= 5) ||
      status === 'Overdue' ||
      status === 'Suspended'
    );
  });

  /**
   * Banner severity based on subscription status lifecycle:
   * - Active (pre-expiry): Info (blue) - gentle reminder
   * - Overdue (grace period): Warning (yellow) - urgent, payment needed soon
   * - Suspended (read-only): Error (red) - critical, limited access
   */
  readonly subsSeverity = computed<{
    severity: PrimeNGBadgeSeverity;
    icon: string;
    messageSeverity: PrimeNGMessageSeverity;
  }>(() => {
    const status = this.#status();

    switch (status) {
      case 'Active':
        // Pre-expiry warning (5 days before subscription ends)
        return { severity: 'info', icon: 'pi pi-info-circle', messageSeverity: 'info' };
      case 'Overdue':
        // Grace period - subscription expired but still have access
        return { severity: 'warn', icon: 'pi pi-exclamation-triangle', messageSeverity: 'warn' };
      case 'Suspended':
        // Grace period expired - read-only access only
        return { severity: 'danger', icon: 'pi pi-times-circle', messageSeverity: 'error' };
      default:
        return { severity: 'info', icon: 'pi pi-info-circle', messageSeverity: 'info' };
    }
  });

  /**
   * Banner message and title: Frontend generates Turkish messages based on status + days
   * Modern SaaS pattern: Backend sends data, frontend generates localized messages
   */
  readonly subsMessage = computed<{ title: string; message: string }>(() => {
    const status = this.#status();
    const days = this.#daysRemaining();
    const isTrial = this.#isTrial();

    // Generate messages based on status + days + trial
    switch (status) {
      case 'Active':
        // Pre-expiry warning (≤5 days until subscription ends)
        if (days !== null && days <= 5) {
          // Trial-specific message
          if (isTrial) {
            const trialKey = this.#getDaysBannerKey(
              days,
              'subscription.banner.trialExpiringTodayMessage',
              'subscription.banner.trialExpiringOneDayMessage',
              'subscription.banner.trialExpiringMessage',
            );
            return {
              title: this.#t('subscription.banner.trialExpiringTitle'),
              message: this.#t(trialKey, { days }),
            };
          }

          // Regular subscription message
          const activeKey = this.#getDaysBannerKey(
            days,
            'subscription.banner.activeTodayMessage',
            'subscription.banner.activeOneDayMessage',
            'subscription.banner.activeMessage',
          );
          return {
            title: this.#t('subscription.banner.activeTitle'),
            message: this.#t(activeKey, { days }),
          };
        }
        return { title: '', message: '' };

      case 'Overdue':
        // Grace period (subscription expired but still have access)
        if (days !== null && days >= 0) {
          const overdueKey = this.#getDaysBannerKey(
            days,
            'subscription.banner.overdueWithDaysTodayMessage',
            'subscription.banner.overdueWithDaysOneDayMessage',
            'subscription.banner.overdueWithDaysMessage',
          );
          return {
            title: this.#t('subscription.banner.overdueWithDaysTitle'),
            message: this.#t(overdueKey, { days }),
          };
        }
        return {
          title: this.#t('subscription.banner.overdueTitle'),
          message: this.#t('subscription.banner.overdueMessage'),
        };

      case 'Suspended':
        // Grace period expired (read-only access)
        return {
          title: this.#t('subscription.banner.suspendedTitle'),
          message: this.#t('subscription.banner.suspendedMessage'),
        };

      default:
        return { title: '', message: '' };
    }
  });

  /** Selects the correct i18n key based on the number of days remaining. */
  #getDaysBannerKey(days: number, todayKey: string, oneDayKey: string, pluralKey: string): string {
    if (days === 0) return todayKey;
    if (days === 1) return oneDayKey;
    return pluralKey;
  }

  // State setters (called by interceptor or components)
  setStatus(status: SubscriptionStatus): void {
    this.#status.set(status);
  }

  setAccessLevel(level: AccessLevel): void {
    this.#accessLevel.set(level);
  }

  setDaysRemaining(days: number | null): void {
    this.#daysRemaining.set(days);
  }

  setIsTrial(isTrial: boolean): void {
    this.#isTrial.set(isTrial);
  }

  // Bulk update (called by interceptor)
  updateSubscriptionState(
    status: SubscriptionStatus,
    accessLevel: AccessLevel,
    daysRemaining: number | null,
    isTrial: boolean = false,
  ): void {
    this.#status.set(status);
    this.#accessLevel.set(accessLevel);
    this.#daysRemaining.set(daysRemaining);
    this.#isTrial.set(isTrial);
  }

  // Reset to default (on logout)
  reset(): void {
    this.#status.set('Active');
    this.#accessLevel.set('Full');
    this.#daysRemaining.set(null);
    this.#isTrial.set(false);
  }
}
