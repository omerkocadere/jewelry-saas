/**
 * Error codes returned by the backend API.
 * Only add an entry here when Angular must trigger a different control flow for that specific code.
 * For displaying the error message only, use t(code) via Transloco — no constant needed.
 */
export const ErrorCodes = {
  // 403 — suspended subscription tried a write operation (api-error-handler-service.ts)
  SUBSCRIPTION_SUSPENDED_WRITE_ATTEMPT: 'Subscription.Suspended.WriteAttempt',
} as const;

export type ErrorCode = (typeof ErrorCodes)[keyof typeof ErrorCodes];
