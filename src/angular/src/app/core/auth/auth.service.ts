import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  AccessTokenResponse,
  UsersClient,
  LoginRequest,
  RefreshRequest,
  RegisterUserCommand,
  UserProfileDto,
} from '@core/api/api-client';
import { SessionStore } from '@core/state';
import { BehaviorSubject, Observable, firstValueFrom, of, switchMap, tap } from 'rxjs';

/**
 * Authentication Service
 *
 * Token Configuration (.NET defaults):
 * - Access Token: 1 hour - stored in memory (signal)
 * - Refresh Token: 14 days - stored in localStorage
 *
 * Storage Strategy:
 * - Access Token: Memory only (signal) - lost on page refresh, re-obtained via refresh
 * - Refresh Token: localStorage - persists across browser sessions
 *
 * Security Model:
 * - Refresh tokens are validated against SecurityStamp on server
 * - Password change invalidates all refresh tokens immediately
 * - "Logout All Devices" feature can be added via UpdateSecurityStampAsync
 *
 * Session Restoration:
 * - On app init, initialize() attempts to restore session via refresh token
 * - If refresh token is valid, new access token is obtained
 * - If refresh token is expired/invalid (14 days or SecurityStamp changed), user must re-login
 *
 * Why localStorage over sessionStorage:
 * - Better UX: Session persists across tab close/browser restart
 * - Acceptable risk: XSS is the threat regardless of storage type
 * - Server-side control: SecurityStamp provides revocation capability
 */
@Injectable({
  providedIn: 'root',
})
export class AuthService {
  private readonly apiClient = inject(UsersClient);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);

  private readonly REFRESH_TOKEN_KEY = 'kuyumsmart_refresh_token';
  private readonly TOKEN_EXPIRY_KEY = 'kuyumsmart_token_expiry';

  /**
   * Token refresh coordination state.
   * Kept here (not in the interceptor module) so that SSR, lazy routes,
   * and parallel-request scenarios all share a single, stable instance.
   */
  isRefreshing = false;
  readonly refreshTokenSubject = new BehaviorSubject<string | null>(null);

  // In-memory token storage (signal-based)
  // Access token lives only in memory - cleared on page refresh
  readonly #accessToken = signal<string | null>(null);
  readonly #tokenExpiry = signal<Date | null>(null);

  /**
   * Initialize authentication state on app startup.
   * Called via APP_INITIALIZER to ensure auth is ready before app renders.
   * Returns a Promise so Angular waits for it.
   */
  async initialize(): Promise<void> {
    await this.tryRestoreSession();
  }

  /**
   * Login with email and password
   * Automatically fetches user profile after successful login
   *
   * Error Handling Strategy:
   * - 401: Auth interceptor handles (attempts refresh, then logout)
   * - 402: Subscription interceptor handles (redirects to payment page)
   * - 403: Subscription interceptor handles subscription-related 403s
   * - Other errors: Propagated to caller (component shows error message)
   *
   * Note: We DON'T handle errors here because:
   * 1. Interceptors handle all HTTP errors appropriately
   * 2. Network/server errors shouldn't clear auth state
   * 3. Component layer handles displaying errors to user
   */
  login(request: LoginRequest): Observable<UserProfileDto> {
    return this.apiClient.login(request).pipe(
      tap((response) => this.handleAuthResponse(response)),
      switchMap(() => this.fetchCurrentUserProfile()),
      // No catchError needed - all errors handled by interceptors or component
    );
  }

  register(request: RegisterUserCommand): Observable<void> {
    return this.apiClient.registerUser(request);
  }

  /**
   * Refresh the access token using stored refresh token
   * Note: Error handling delegated to caller (auth interceptor/tryRestoreSession)
   */
  refreshToken(): Observable<AccessTokenResponse | null> {
    const refreshToken = this.getStoredRefreshToken();

    if (!refreshToken) {
      this.clearAuthState();
      return of(null);
    }

    const request: RefreshRequest = { refreshToken };

    return this.apiClient
      .refresh(request)
      .pipe(tap((response) => this.handleAuthResponse(response)));
  }

  /**
   * Fetch current user profile from the server
   * Uses custom /api/users/profile endpoint with extended user info (name, roles)
   *
   * Error Handling:
   * - Errors are propagated to caller (login/tryRestoreSession)
   * - 401 errors: Auth interceptor handles (refresh attempt → logout if fails)
   * - Network/server errors: Caller decides what to do (retry, show error, etc.)
   * - We DON'T clear state here to allow retry logic in callers
   */
  fetchCurrentUserProfile(): Observable<UserProfileDto> {
    return this.apiClient.getProfile().pipe(
      tap((profile) => {
        this.sessionStore.setUser(profile);
        this.sessionStore.setRoles(profile.roles);
      }),
    );
  }

  /**
   * Logout - clear all tokens and redirect to login
   */
  logout(): void {
    this.clearAuthState();
    this.router.navigate(['/login']);
  }

  /**
   * Get the current access token for HTTP interceptor
   */
  getAccessToken(): string | null {
    // If token is expired, return null (interceptor will trigger refresh)
    if (this.isTokenExpired()) {
      return null;
    }
    return this.#accessToken();
  }

  /**
   * Check if the current token is expired or about to expire (within 1 minute)
   */
  isTokenExpired(): boolean {
    const expiry = this.#tokenExpiry();
    if (!expiry) return true;

    // Consider expired if less than 1 minute remaining
    const bufferMs = 60 * 1000; // 1 minute buffer
    return Date.now() > expiry.getTime() - bufferMs;
  }

  /**
   * Check if we have a refresh token stored
   */
  hasRefreshToken(): boolean {
    return !!this.getStoredRefreshToken();
  }

  /**
   * Manually set tokens (used by ImpersonationService)
   * @param accessToken New access token
   * @param refreshToken New refresh token
   * @param expiresIn Expiration time in seconds
   */
  setTokens(accessToken: string, refreshToken: string, expiresIn: number): void {
    this.#accessToken.set(accessToken);

    const expiryDate = new Date(Date.now() + expiresIn * 1000);
    this.#tokenExpiry.set(expiryDate);

    this.storeRefreshToken(refreshToken);
    localStorage.setItem(this.TOKEN_EXPIRY_KEY, expiryDate.toISOString());
  }

  // Private Methods

  /**
   * Clear authentication state (tokens + session)
   * Centralized cleanup to avoid code duplication
   */
  private clearAuthState(): void {
    this.clearTokens();
    this.sessionStore.clearSession();
  }

  /**
   * Handle successful auth response - store tokens
   */
  private handleAuthResponse(response: AccessTokenResponse): void {
    // Store access token in memory only
    this.#accessToken.set(response.accessToken);

    // Calculate and store expiry time
    // expiresIn is in SECONDS, Date.now() is in MILLISECONDS
    // So we multiply by 1000 to convert seconds to milliseconds
    // Note: We store the expiry as provided by the server, without adjusting for network latency or clock skew at this point.
    // The 1-minute buffer to account for network latency and clock skew is applied only during expiry checks (see isTokenExpired()).
    const expiryDate = new Date(Date.now() + response.expiresIn * 1000);
    this.#tokenExpiry.set(expiryDate);

    // Store refresh token in localStorage
    // Persists across browser sessions for better UX
    this.storeRefreshToken(response.refreshToken);

    // Store expiry for debugging purposes (optional)
    localStorage.setItem(this.TOKEN_EXPIRY_KEY, expiryDate.toISOString());
  }

  /**
   * Try to restore session on app initialization
   * If we have a valid refresh token, attempt to get a new access token
   */
  private async tryRestoreSession(): Promise<void> {
    const refreshToken = this.getStoredRefreshToken();

    if (!refreshToken) {
      // No refresh token = no session to restore
      return;
    }

    try {
      // Attempt to get new access token using refresh token
      const response = await firstValueFrom(this.refreshToken());

      if (response) {
        // Successfully restored session, fetch user info
        // If fetchCurrentUser fails, catch block will handle cleanup
        await firstValueFrom(this.fetchCurrentUserProfile());
      }
    } catch {
      // Refresh or profile fetch failed, clear everything - user needs to login again
      this.clearAuthState();
    }
  }

  /**
   * Store refresh token in localStorage
   * Persists across browser sessions until explicitly cleared or expired
   */
  private storeRefreshToken(token: string): void {
    localStorage.setItem(this.REFRESH_TOKEN_KEY, token);
  }

  /**
   * Get stored refresh token from localStorage
   */
  private getStoredRefreshToken(): string | null {
    return localStorage.getItem(this.REFRESH_TOKEN_KEY);
  }

  /**
   * Clear all stored tokens
   */
  private clearTokens(): void {
    this.#accessToken.set(null);
    this.#tokenExpiry.set(null);
    localStorage.removeItem(this.REFRESH_TOKEN_KEY);
    localStorage.removeItem(this.TOKEN_EXPIRY_KEY);
  }
}
