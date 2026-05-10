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
  // Default to Inactive/PaymentOnly as the safest loading state.
  // The real status is set on the first API response via HTTP interceptor.
  // Using restrictive defaults prevents a flash of full access before the
  // subscription status is loaded from the backend.
  readonly #status = signal<SubscriptionStatus>('Inactive');
  readonly #accessLevel = signal<AccessLevel>('PaymentOnly');
  // Days remaining until status changes (meaning depends on status: Active=period end, Overdue=grace end, Suspended=suspension end)
  readonly #daysRemaining = signal<number | null>(null);
  readonly #isTrial = signal(false);
  readonly #isVip = signal(false);
  readonly #t = injectT();

  /** True when the current session belongs to a VIP tenant (bypasses all subscription enforcement). */
  readonly isVip = this.#isVip.asReadonly();

  // Computed signals (derived state)
  // VIP tenants receive full server-side access regardless of AccessLevel header value.
  // The backend sets X-Access-Level to the real subscription state even for VIP tenants;
  // we override the gates here so the UI stays unlocked for VIP sessions.
  readonly isReadOnly = computed(() => this.#accessLevel() === 'ReadOnly' && !this.#isVip());
  readonly isPaymentOnly = computed(() => this.#accessLevel() === 'PaymentOnly' && !this.#isVip());
  readonly canEdit = computed(() => this.#accessLevel() === 'Full' || this.#isVip());

  /**
   * Show payment banner in two phases:
   * 1. Suspended (grace period expired - read-only access)
   * 2. Inactive (subscription fully expired - payment required)
   *
   * Note: Active (pre-expiry) and Overdue warnings use showNotification, not this banner.
   * VIP tenants bypass all subscription enforcement — banner is always hidden.
   */
  readonly showPaymentBanner = computed(() => {
    if (this.#isVip()) return false;
    const status = this.#status();
    return status === 'Suspended' || status === 'Inactive';
  });

  readonly showNotification = computed(() => {
    if (this.#isVip()) return false;
    const status = this.#status();
    const days = this.#daysRemaining();

    // Show banner if:
    // 1. Active + ≤5 days remaining (pre-expiry warning)
    // 2. Overdue (grace period)
    // 3. Suspended (read-only mode)
    // 4. Inactive (fully expired)
    return (
      (status === 'Active' && days !== null && days <= 5) ||
      status === 'Overdue' ||
      status === 'Suspended' ||
      status === 'Inactive'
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
      case 'Inactive':
        // Subscription fully expired - payment required
        return { severity: 'danger', icon: 'pi pi-ban', messageSeverity: 'error' };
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

      case 'Inactive':
        // Subscription fully expired — no access
        if (isTrial) {
          return {
            title: this.#t('subscription.banner.trialExpiredTitle'),
            message: this.#t('subscription.banner.trialExpiredMessage'),
          };
        }
        return {
          title: this.#t('subscription.banner.inactiveTitle'),
          message: this.#t('subscription.banner.inactiveMessage'),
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

  setIsVip(isVip: boolean): void {
    this.#isVip.set(isVip);
  }

  // Bulk update (called by interceptor)
  updateSubscriptionState(
    status: SubscriptionStatus,
    accessLevel: AccessLevel,
    daysRemaining: number | null,
    isTrial = false,
    isVip = false,
  ): void {
    this.#status.set(status);
    this.#accessLevel.set(accessLevel);
    this.#daysRemaining.set(daysRemaining);
    this.#isTrial.set(isTrial);
    this.#isVip.set(isVip);
  }

  // Reset to default (on logout)
  reset(): void {
    this.#status.set('Active');
    this.#accessLevel.set('Full');
    this.#daysRemaining.set(null);
    this.#isTrial.set(false);
    this.#isVip.set(false);
  }
}
