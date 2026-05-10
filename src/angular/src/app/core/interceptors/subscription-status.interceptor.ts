import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { AccessLevel, SubscriptionStatus } from '@core/api/api-client';
import { SubscriptionStore } from '@core/state';
import { tap } from 'rxjs';

/**
 * Valid SubscriptionStatus values — derived from the generated type alias.
 * `satisfies` ensures compile-time alignment with the api-client type.
 */
const SUBSCRIPTION_STATUS_VALUES = [
  'Active',
  'Overdue',
  'Suspended',
  'Inactive',
] as const satisfies SubscriptionStatus[];

/**
 * Valid AccessLevel values — derived from the generated type alias.
 * `satisfies` ensures compile-time alignment with the api-client type.
 */
const ACCESS_LEVEL_VALUES = ['Full', 'ReadOnly', 'PaymentOnly'] as const satisfies AccessLevel[];

/**
 * Type-safe header value parser. Returns `null` for unknown/invalid values
 * instead of silently casting an arbitrary string to a union type.
 */
function parseHeaderValue<T extends string>(value: string, validValues: readonly T[]): T | null {
  return (validValues as readonly string[]).includes(value) ? (value as T) : null;
}

/**
 * Subscription Status Interceptor
 *
 * Intercepts HTTP responses to:
 * 1. Parse subscription-related headers (X-Subscription-Status, X-Access-Level, X-Days-Remaining, X-Is-Trial)
 * 2. Update the SubscriptionStore with current subscription state
 *
 * This interceptor runs after auth and loading interceptors in the chain.
 *
 * Modern SaaS Pattern:
 * - Backend sends ONLY data (status, access level, days remaining)
 * - Frontend generates localized messages (Turkish) based on status + days
 * - Error handler creates messages from error codes (e.g., "Subscription.Inactive")
 */
export const subscriptionStatusInterceptor: HttpInterceptorFn = (req, next) => {
  const subscriptionStore = inject(SubscriptionStore);

  /**
   * Helper function to extract and update subscription headers.
   * Modern SaaS: Backend sends only data (status, access, days remaining, isTrial), no messages.
   */
  const extractSubscriptionHeaders = (headers: HttpResponse<unknown>['headers']): void => {
    const statusHeader = headers.get('X-Subscription-Status');
    const accessLevelHeader = headers.get('X-Access-Level');
    const daysRemainingHeader = headers.get('X-Days-Remaining');
    const isTrialHeader = headers.get('X-Is-Trial');
    const isVipHeader = headers.get('X-Is-Vip');

    if (statusHeader && accessLevelHeader) {
      const status = parseHeaderValue<SubscriptionStatus>(statusHeader, SUBSCRIPTION_STATUS_VALUES);
      const accessLevel = parseHeaderValue<AccessLevel>(accessLevelHeader, ACCESS_LEVEL_VALUES);

      // Do not update store if either header contains an unrecognised value.
      if (!status || !accessLevel) return;

      // Parse days remaining (may be null)
      // Meaning depends on status: Active=period end, Overdue=grace end, Suspended=suspension end
      const parsedDays = daysRemainingHeader ? Number.parseInt(daysRemainingHeader, 10) : null;
      const daysRemaining = parsedDays !== null && !Number.isNaN(parsedDays) ? parsedDays : null;

      // Parse isTrial (default false if not present or invalid)
      const isTrial = isTrialHeader?.toLowerCase() === 'true';

      // Parse isVip (default false if not present or invalid)
      const isVip = isVipHeader?.toLowerCase() === 'true';

      // Update store with latest subscription state (data only, no messages)
      subscriptionStore.updateSubscriptionState(status, accessLevel, daysRemaining, isTrial, isVip);
    }
  };

  return next(req).pipe(
    tap({
      // SUCCESS: 2xx responses
      next: (event) => {
        if (event instanceof HttpResponse) {
          extractSubscriptionHeaders(event.headers);
        }
      },

      // ERROR: 4xx/5xx responses
      // Backend may send subscription headers even in error responses
      error: (error: unknown) => {
        if (error instanceof HttpErrorResponse) {
          extractSubscriptionHeaders(error.headers);
        }
      },
    }),
  );
};
