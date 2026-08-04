import { HttpContext } from '@angular/common/http';
import { inject, signal, Service } from '@angular/core';
import { Router } from '@angular/router';
import type { LoginCommand, UserProfileDto } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { LanguageManager } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { SessionStore, SubscriptionStore } from '@core/state';
import { EMPTY, Observable, catchError, finalize, lastValueFrom, map, tap } from 'rxjs';
import { CrossTabAuthChannel } from './cross-tab-auth.channel';

/**
 * Authentication Service — Cookie-based
 *
 * Token management is completely removed. Browser + backend manage the cookie automatically.
 * - Sliding expiration (7 days) replaces the refresh token mechanism.
 * - No token is stored in the frontend, no header is added, refresh endpoint is not called.
 * - 401 = cookie expired or SecurityStamp changed → interceptor logs out.
 */
@Service()
export class AuthManager {
  private readonly apiClient = inject(UsersService);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly language = inject(LanguageManager);
  private readonly crossTab = inject(CrossTabAuthChannel);

  /**
   * Prevents the interceptor from triggering on 401 responses during APP_INITIALIZER.
   * If there is no cookie while initialize() runs, a 401 is returned — this is expected, logout should not be triggered.
   */
  readonly #initializing = signal(false);
  readonly isInitializing = this.#initializing.asReadonly();

  /**
   * Concurrent 401 guard — prevents N simultaneous 401 responses from calling logout() N times.
   * Also prevents interceptor from triggering during remote logout handling.
   * It is reset when login() succeeds.
   */
  readonly #loggingOut = signal(false);
  readonly isLoggingOut = this.#loggingOut.asReadonly();

  constructor() {
    this.listenCrossTab();
  }

  /**
   * Session restore at app startup.
   * If the cookie is valid, the profile is fetched and SessionStore is updated.
   * If there is no cookie or it is expired, it continues silently — guards redirect to login.
   * provideAppInitializer accepts both Promise and Observable.
   */
  initialize(): Observable<void> {
    this.#initializing.set(true);
    return this.fetchCurrentUserProfile(true).pipe(
      map(() => void 0),
      catchError(() => EMPTY),
      finalize(() => this.#initializing.set(false)),
    );
  }

  /** Re-reads the profile into SessionStore and tells the other tabs — after the user edits it. */
  async refreshSession(): Promise<void> {
    await lastValueFrom(this.fetchCurrentUserProfile());
    this.broadcastSessionUpdate();
  }

  /**
   * Login — Calls the custom /api/Users/login endpoint (LoginCommand).
   * Backend atomically increments SessionVersion (invalidating all other active sessions),
   * then sets a persistent 7-day HttpOnly auth cookie.
   * After the cookie is set, the profile is fetched to populate SessionStore.
   */
  async login(request: LoginCommand): Promise<UserProfileDto> {
    try {
      await lastValueFrom(this.apiClient.loginUser(request));
      const profile = await lastValueFrom(this.fetchCurrentUserProfile());
      this.crossTab.broadcast({ type: 'LOGIN' });
      return profile;
    } finally {
      // Released on success and on failure alike.
      this.#loggingOut.set(false);
    }
  }

  /**
   * Logout — first clears local state (responsive UX), then fire-and-forget to backend.
   * Backend clears the HttpOnly cookie.
   * If backend is unreachable, the cookie will expire in 7 days via sliding expiration.
   */
  logout(): void {
    if (this.#loggingOut()) return;
    this.#loggingOut.set(true);

    this.crossTab.broadcast({ type: 'LOGOUT' });
    this.clearLocalSession();
    this.apiClient
      .logout()
      .pipe(catchError(() => EMPTY))
      .subscribe();
  }

  /**
   * Fetch the current user's profile.
   * Works if the cookie is valid. Used in login, impersonation, and app init.
   *
   * @param anticipates401 Marks a call whose 401 is an *answer*, not a fault — the startup probe in
   *   {@link initialize}, where "is there a session?" is the entire question and "no" is a normal
   *   reply. It sets `SUPPRESS_ERRORS` to `'all'`, which is how this app tells the global error
   *   interceptor that the caller owns the failure. Leave it false anywhere a session is already
   *   supposed to exist (login, impersonation) — there, a 401 really is a fault worth reporting.
   */
  fetchCurrentUserProfile(anticipates401 = false): Observable<UserProfileDto> {
    const context = anticipates401 ? new HttpContext().set(SUPPRESS_ERRORS, 'all') : undefined;

    return this.apiClient.getProfile({ context }).pipe(
      tap((profile) => {
        // Roles, store assignment and plan modules all derive from the profile inside
        // SessionStore, so this single write is the whole session update.
        this.sessionStore.setUser(profile);
        this.language.syncFromProfile(profile.preferredLanguage);
        // SuperAdmin has no tenant, so the backend never sends subscription headers.
        // Without this, the store stays at the default PaymentOnly state.
        if (this.sessionStore.isSuperAdmin()) {
          this.subscriptionStore.updateSubscriptionState('Active', 'Full', null);
        }
      }),
    );
  }

  /**
   * Notifies other tabs that the session has changed (profile update, impersonation, etc.).
   * Called by components/services after a successful local state change.
   */
  broadcastSessionUpdate(): void {
    this.crossTab.broadcast({ type: 'SESSION_UPDATED' });
  }

  private listenCrossTab(): void {
    this.crossTab.messages$.subscribe((msg) => {
      if (this.#initializing()) return;

      switch (msg.type) {
        case 'LOGIN':
        case 'SESSION_UPDATED':
          // Reset loggingOut — a remote login invalidates any prior logout state on this tab.
          this.#loggingOut.set(false);
          this.handleRemoteSessionChange();
          break;
        case 'LOGOUT':
          if (this.#loggingOut()) return;
          this.#loggingOut.set(true);
          this.clearLocalSession();
          break;
      }
    });
  }

  /** Clears session state and returns to the login page — shared by local and remote logout. */
  private clearLocalSession(): void {
    this.sessionStore.clearSession();
    this.subscriptionStore.reset();
    // `void` like every other unawaited navigation here — a cancelled one rejects, and nothing
    // in this method can act on that.
    void this.router.navigate(['/login']);
  }

  /** Another tab logged in or updated session — refresh local profile from backend. */
  private handleRemoteSessionChange(): void {
    this.fetchCurrentUserProfile()
      .pipe(catchError(() => EMPTY))
      .subscribe(() => {
        // If this tab is still on a guest page (login/register), redirect to home
        const url = this.router.url;
        if (url.startsWith('/login') || url.startsWith('/register')) {
          void this.router.navigate(['/home']);
        }
      });
  }
}
