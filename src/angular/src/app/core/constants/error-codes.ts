/**
 * Error codes returned by the backend API.
 * Only add an entry here when Angular must trigger a different control flow for that specific code.
 * For displaying the error message only, use t(code) via Transloco — no constant needed.
 */
export const ErrorCodes = {
  SUBSCRIPTION_SUSPENDED_WRITE_ATTEMPT: 'Subscription.Suspended.WriteAttempt',
  SUBSCRIPTION_INACTIVE: 'Subscription.Inactive',
  SUBSCRIPTION_NOT_FOUND: 'Subscription.NotFound',
  SUBSCRIPTION_LIMIT_REACHED: 'Subscription.LimitReached',

  // Add other error codes as needed
  // Product Errors
  PRODUCT_NOT_FOUND: 'Product.NotFound',
  PRODUCT_DUPLICATE: 'Product.Duplicate',

  // Store Errors
  STORE_NOT_FOUND: 'Store.NotFound',
  STORE_LIMIT_REACHED: 'Store.LimitReached',

  // User Errors
  USER_NOT_FOUND: 'User.NotFound',
  USER_UNAUTHORIZED: 'User.Unauthorized',
} as const;

// Type for error codes
export type ErrorCode = (typeof ErrorCodes)[keyof typeof ErrorCodes];
