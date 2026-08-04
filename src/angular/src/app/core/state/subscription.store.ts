import { computed, signal, Service } from '@angular/core';
import type { AccessLevel, SubscriptionStatus } from '@core/api/models';

/** The full set of subscription facts the backend sends, moved around as one value. */
interface SubscriptionState {
  status: SubscriptionStatus;
  /** Days until the status changes: Active=period end, Overdue=grace end, Suspended=suspension end. */
  daysRemaining: number | null;
  accessLevel: AccessLevel;
  isTrial: boolean;
  isVip: boolean;
}

/**
 * What we assume whenever the real subscription state is unknown — before the first API
 * response, and again after logout. Deliberately the most restrictive combination: assuming
 * no access until the backend says otherwise avoids a flash of full access, whereas the
 * permissive assumption would briefly render an unlocked UI to a user who may not have paid.
 */
const UNKNOWN_SUBSCRIPTION: SubscriptionState = {
  status: 'Inactive',
  daysRemaining: null,
  accessLevel: 'PaymentOnly',
  isTrial: false,
  isVip: false,
};

/**
 * Subscription Store - Centralized state management for subscription status
 *
 * This store tracks the user's subscription status and computes derived states
 * for UI elements like banners, read-only modes, and access restrictions.
 *
 * The real status arrives on every API response via the subscription-status interceptor.
 */
@Service()
export class SubscriptionStore {
  /**
   * One signal for the whole subscription, not five parallel ones: the backend sends these
   * facts together in a single response, so they update together and can never be observed
   * half-applied (e.g. the new status against the previous access level).
   *
   * `equal` is not an optimisation detail — it is what makes the object signal behave like the five
   * primitives it replaces. The interceptor writes a *fresh literal* on every single API response
   * (the backend stamps the subscription headers on every authenticated `/api/*` reply), and a new
   * object is never `Object.is`-equal to the last one. Without this, each response would notify
   * consumers, and `isPaymentOnly` feeds AppShell's menu — so every request would mark the shell
   * dirty and schedule a change-detection tick in an app that is deliberately zoneless. Five field
   * comparisons per response instead.
   */
  readonly #state = signal(UNKNOWN_SUBSCRIPTION, {
    equal: (a, b) =>
      a.status === b.status &&
      a.accessLevel === b.accessLevel &&
      a.daysRemaining === b.daysRemaining &&
      a.isTrial === b.isTrial &&
      a.isVip === b.isVip,
  });
  // Field-level computeds rather than direct `#state()` reads. `equal` above already absorbs the
  // no-change case; these cover the other one — when a *different* field moves. A ticking
  // `daysRemaining` must not invalidate everything keyed on `status`.
  readonly status = computed(() => this.#state().status);
  readonly daysRemaining = computed(() => this.#state().daysRemaining);
  readonly isTrial = computed(() => this.#state().isTrial);

  readonly #accessLevel = computed(() => this.#state().accessLevel);

  /** True when the current session belongs to a VIP tenant (bypasses all subscription enforcement). */
  readonly #isVip = computed(() => this.#state().isVip);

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
    const status = this.status();
    return status === 'Suspended' || status === 'Inactive';
  });

  readonly showNotification = computed(() => {
    if (this.#isVip()) return false;
    const status = this.status();
    const days = this.daysRemaining();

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

  /** Applies the subscription headers from an API response. Called by the interceptor. */
  updateSubscriptionState(
    status: SubscriptionStatus,
    accessLevel: AccessLevel,
    daysRemaining: number | null,
    isTrial = false,
    isVip = false,
  ): void {
    this.#state.set({ status, accessLevel, daysRemaining, isTrial, isVip });
  }

  /**
   * Drops back to the restrictive defaults on logout, so the next session can't briefly
   * inherit the previous user's access level before its first API response lands.
   */
  reset(): void {
    this.#state.set(UNKNOWN_SUBSCRIPTION);
  }
}
