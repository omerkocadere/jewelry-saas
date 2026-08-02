import { HttpContextToken } from '@angular/common/http';

/**
 * Set on a request whose caller handles the failure itself, telling {@link errorInterceptor} not to
 * toast it. The startup session probe's 401 ("no cookie yet") is the canonical case.
 *
 * Import it from this path, not from the `@core/interceptors` barrel — the barrel re-exports
 * `error.interceptor` and so drags `ApiErrorHandler` → `@core/ui` → `@core/state` in behind a token
 * that is one line of code, which is also how the barrel ends up closing an import cycle through
 * `@core/auth`. Keeping the token in a leaf module is what makes the cheap import possible.
 */
export const SUPPRESS_ERROR_TOAST = new HttpContextToken<boolean>(() => false);
