import { safeParseUrl } from '@core/utils/url.utils';

/**
 * Endpoints a logged-out visitor sends credentials to:
 *
 *  /api/Users/login    → sign-in
 *  /api/Users/register → registration
 *
 * Their 401 means "wrong credentials", not "your session expired", so auth.interceptor must not log
 * the user out on it — the login and register forms show the failure themselves. Add a new
 * anonymous credential endpoint here and the interceptor follows. The password change is not one:
 * a wrong current password answers 400 on its field, and a 401 there is a session that ended.
 *
 * Matches a parsed pathname, not `startsWith` on the raw URL — otherwise "/api/Users/register-device"
 * would count as a credential endpoint.
 */
export function isCredentialEndpoint(url: string): boolean {
  const path = safeParseUrl(url)?.pathname ?? '';
  return path === '/api/Users/login' || path === '/api/Users/register';
}
