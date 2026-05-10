import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  LoginCommand,
  RegisterUserCommand,
  UserProfileDto,
  UsersClient,
} from '@core/api/api-client';
import { LanguageService } from '@core/i18n';
import { SessionStore, SubscriptionStore } from '@core/state';
import { EMPTY, Observable, catchError, finalize, map, switchMap, tap } from 'rxjs';
import { CrossTabAuthChannel } from './cross-tab-auth.channel';

/**
 * Authentication Service — Cookie-based
 *
 * Token management is completely removed. Browser + backend manage the cookie automatically.
 * - Sliding expiration (7 days) replaces the refresh token mechanism.
 * - No token is stored in the frontend, no header is added, refresh endpoint is not called.
 * - 401 = cookie expired or SecurityStamp changed → interceptor logs out.
 */
@Injectable({
  providedIn: 'root',
})
export class AuthService {
  private readonly apiClient = inject(UsersClient);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  private readonly subscriptionStore = inject(SubscriptionStore);
  private readonly languageService = inject(LanguageService);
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
    return this.fetchCurrentUserProfile().pipe(
      map(() => void 0),
      catchError(() => EMPTY),
      finalize(() => this.#initializing.set(false)),
    );
  }

  /**
   * Login — Calls the custom /api/Users/login endpoint (LoginCommand).
   * Backend atomically increments SessionVersion (invalidating all other active sessions),
   * then sets a persistent 7-day HttpOnly auth cookie.
   * After the cookie is set, the profile is fetched to populate SessionStore.
   */
  login(request: LoginCommand): Observable<UserProfileDto> {
    return this.apiClient.loginUser(request).pipe(
      // Reset the guard on success, error, or unsubscription (e.g. component destroyed mid-request).
      finalize(() => this.#loggingOut.set(false)),
      switchMap(() => this.fetchCurrentUserProfile()),
      tap(() => this.crossTab.broadcast({ type: 'LOGIN' })),
    );
  }

  /**
   * Register
   */
  register(request: RegisterUserCommand): Observable<void> {
    return this.apiClient.registerUser(request);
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
    this.sessionStore.clearSession();
    this.subscriptionStore.reset();
    this.router.navigate(['/login']);
    this.apiClient
      .logout()
      .pipe(catchError(() => EMPTY))
      .subscribe();
  }

  /**
   * Fetch the current user's profile.
   * Works if the cookie is valid. Used in login, impersonation, and app init.
   */
  fetchCurrentUserProfile(): Observable<UserProfileDto> {
    return this.apiClient.getProfile().pipe(
      tap((profile) => {
        this.sessionStore.setUser(profile);
        this.sessionStore.setRoles(profile.roles);
        this.languageService.syncFromProfile(profile.preferredLanguage);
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
          this.sessionStore.clearSession();
          this.subscriptionStore.reset();
          this.router.navigate(['/login']);
          break;
      }
    });
  }

  /** Another tab logged in or updated session — refresh local profile from backend. */
  private handleRemoteSessionChange(): void {
    this.fetchCurrentUserProfile()
      .pipe(catchError(() => EMPTY))
      .subscribe(() => {
        // If this tab is still on a guest page (login/register), redirect to home
        const url = this.router.url;
        if (url.startsWith('/login') || url.startsWith('/register')) {
          this.router.navigate(['/home']);
        }
      });
  }
}
