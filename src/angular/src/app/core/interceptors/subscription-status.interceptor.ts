import { HttpErrorResponse, HttpInterceptorFn, HttpResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { tap } from 'rxjs';
import { AccessLevel, SubscriptionStatus } from '../api/api-client';
import { SubscriptionStore } from '../state/subscription.store';

/**
 * Subscription Status Interceptor
 *
 * Intercepts HTTP responses to:
 * 1. Parse subscription-related headers (X-Subscription-Status, X-Access-Level, X-Days-Until-Expiry)
 * 2. Update the SubscriptionStore with current subscription state
 *
 * This interceptor runs after auth and loading interceptors in the chain.
 *
 * Modern SaaS Pattern:
 * - Backend sends ONLY data (status, access level, days)
 * - Frontend generates localized messages (Turkish) based on status + days
 * - Error handler creates messages from error codes (e.g., "Subscription.Inactive")
 */
export const subscriptionStatusInterceptor: HttpInterceptorFn = (req, next) => {
  const subscriptionStore = inject(SubscriptionStore);

  /**
   * Helper function to extract and update subscription headers.
   * Modern SaaS: Backend sends only data (status, access, days, isTrial), no messages.
   */
  const extractSubscriptionHeaders = (headers: HttpResponse<unknown>['headers']): void => {
    const statusHeader = headers.get('X-Subscription-Status');
    const accessLevelHeader = headers.get('X-Access-Level');
    const daysUntilExpiryHeader = headers.get('X-Days-Until-Expiry');
    const isTrialHeader = headers.get('X-Is-Trial');

    if (statusHeader && accessLevelHeader) {
      const status = statusHeader as SubscriptionStatus;
      const accessLevel = accessLevelHeader as AccessLevel;

      // Parse days until expiry (may be null)
      const parsedDays = daysUntilExpiryHeader ? Number.parseInt(daysUntilExpiryHeader, 10) : null;
      const daysUntilExpiry = parsedDays !== null && !Number.isNaN(parsedDays) ? parsedDays : null;

      // Parse isTrial (default false if not present or invalid)
      const isTrial = isTrialHeader?.toLowerCase() === 'true';

      // Update store with latest subscription state (data only, no messages)
      subscriptionStore.updateSubscriptionState(status, accessLevel, daysUntilExpiry, isTrial);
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
    })
  );
};
