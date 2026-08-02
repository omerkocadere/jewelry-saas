import { safeParseUrl } from '@shared/utils/url.utils';

/**
 * Endpoints a logged-out visitor calls to obtain a session.
 *
 *  /api/Users/identity/* → login, logout, security stamp (MapIdentityApi)
 *  /api/Users/login      → custom login endpoint
 *  /api/Users/register   → user registration
 *
 * Their 4xx means "wrong credentials", not "your session expired", which makes them the exception
 * to both global error behaviours: auth.interceptor must not log the user out, and ApiErrorHandler
 * must not toast — the login/register form shows the failure itself. Add a new anonymous endpoint
 * here and both follow.
 *
 * Matches a parsed pathname, not `startsWith` on the raw URL — otherwise "/api/Users/register-device"
 * would count as a credential endpoint.
 */
export function isCredentialEndpoint(url: string): boolean {
  const path = safeParseUrl(url)?.pathname ?? '';
  return (
    path.startsWith('/api/Users/identity/') ||
    path === '/api/Users/login' ||
    path === '/api/Users/register'
  );
}
