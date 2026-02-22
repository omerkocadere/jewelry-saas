import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { ImpersonationClient, ImpersonationResponse } from '@core/api/api-client';
import { Observable, tap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/**
 * Impersonation session data stored during impersonation
 */
export interface ImpersonationSession {
  /** Original SuperAdmin access token */
  originalAccessToken: string;
  /** Original SuperAdmin refresh token */
  originalRefreshToken: string;
  /** Impersonated user's tenant ID */
  tenantId: number;
  /** Impersonated user's tenant name */
  tenantName: string;
  /** Impersonated user's ID */
  userId: number;
  /** Impersonated user's display name */
  userName: string;
}

/**
 * Impersonation Service
 *
 * Manages SuperAdmin's ability to login as other users.
 *
 * Flow:
 * 1. SuperAdmin calls impersonate(userId)
 * 2. Service stores original tokens in sessionStorage
 * 3. Service replaces current session with impersonated user's tokens
 * 4. On exitImpersonation(), original tokens are restored
 *
 * Storage:
 * - Original tokens stored in sessionStorage (cleared on browser close)
 * - This ensures impersonation is temporary and doesn't persist
 */
@Injectable({
  providedIn: 'root',
})
export class ImpersonationService {
  private readonly apiClient = inject(ImpersonationClient);
  private readonly authService = inject(AuthService);
  private readonly router = inject(Router);

  private readonly IMPERSONATION_KEY = 'kuyumsmart_impersonation';

  // Impersonation state
  readonly #impersonationSession = signal<ImpersonationSession | null>(null);

  /** Whether the current session is an impersonation */
  readonly isImpersonating = computed(() => this.#impersonationSession() !== null);

  /** Current impersonation session data (null if not impersonating) */
  readonly impersonationSession = this.#impersonationSession.asReadonly();

  constructor() {
    // Restore impersonation state from sessionStorage on app init
    this.restoreImpersonationState();
  }

  /**
   * Impersonate a user as SuperAdmin
   * @param userId The user ID to impersonate
   * @returns Observable that completes when impersonation is successful
   */
  impersonate(userId: number): Observable<ImpersonationResponse> {
    // Store original tokens before impersonation
    const originalAccessToken = this.authService.getAccessToken();
    const originalRefreshToken = this.getRefreshToken();

    if (!originalAccessToken || !originalRefreshToken) {
      console.error('Cannot impersonate: No active session');
      return throwError(() => new Error('No active session'));
    }

    return this.apiClient.impersonateUser(userId).pipe(
      tap((response: ImpersonationResponse) => {
        // Create impersonation session with original tokens
        const session: ImpersonationSession = {
          originalAccessToken,
          originalRefreshToken,
          tenantId: response.tenantId,
          tenantName: response.tenantName,
          userId: response.impersonatedUserId,
          userName: response.impersonatedUserName,
        };

        // Store impersonation session
        this.#impersonationSession.set(session);
        sessionStorage.setItem(this.IMPERSONATION_KEY, JSON.stringify(session));

        // Replace tokens with impersonated user's tokens
        this.authService.setTokens(response.accessToken, response.refreshToken, response.expiresIn);

        // Fetch new user profile (this will update SessionStore)
        this.authService.fetchCurrentUserProfile().subscribe({
          next: () => {
            // Navigate to home after successful impersonation
            this.router.navigate(['/']);
          },
          error: (err) => {
            // If fetching the profile fails, clear impersonation state to avoid inconsistent session
            console.error(
              'Failed to fetch user profile after impersonation. Clearing impersonation state.',
              err,
            );
            this.#impersonationSession.set(null);
            sessionStorage.removeItem(this.IMPERSONATION_KEY);
            // Redirect to login for clean state
            this.router.navigate(['/login']);
          },
        });
      }),
    );
  }

  /**
   * Exit impersonation and return to SuperAdmin session
   */
  exitImpersonation() {
    const session = this.#impersonationSession();

    if (!session) {
      console.warn('Not currently impersonating');
      return;
    }

    // Restore original SuperAdmin tokens
    // We need to calculate a reasonable expiry (use 1 hour as default)
    const expiresIn = 3600;
    this.authService.setTokens(
      session.originalAccessToken,
      session.originalRefreshToken,
      expiresIn,
    );

    // Clear impersonation state
    this.#impersonationSession.set(null);
    sessionStorage.removeItem(this.IMPERSONATION_KEY);

    // Fetch SuperAdmin profile
    this.authService.fetchCurrentUserProfile().subscribe({
      next: () => {
        // Navigate to tenant management page
        this.router.navigate(['/platform/tenants']);
      },
      error: (err) => {
        // If fetching the SuperAdmin profile fails, redirect to login for clean state
        console.error('Failed to fetch SuperAdmin profile after exiting impersonation', err);
        this.authService.logout();
      },
    });
  }

  /**
   * Restore impersonation state from sessionStorage
   */
  private restoreImpersonationState() {
    const stored = sessionStorage.getItem(this.IMPERSONATION_KEY);
    if (stored) {
      try {
        const session: ImpersonationSession = JSON.parse(stored);
        this.#impersonationSession.set(session);
      } catch {
        sessionStorage.removeItem(this.IMPERSONATION_KEY);
      }
    }
  }

  /**
   * Get refresh token from localStorage (same key as AuthService)
   */
  private getRefreshToken(): string | null {
    return localStorage.getItem('kuyumsmart_refresh_token');
  }
}
