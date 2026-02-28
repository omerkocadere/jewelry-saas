import { Injectable, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import {
  LoginRequest,
  RegisterUserCommand,
  UserProfileDto,
  UsersClient,
} from '@core/api/api-client';
import { LanguageService } from '@core/i18n';
import { SessionStore } from '@core/state';
import { EMPTY, Observable, catchError, finalize, map, switchMap, tap } from 'rxjs';

/**
 * Authentication Service — Cookie-based
 *
 * Token management is completely removed. Browser + backend manage the cookie automatically.
 * - Sliding expiration (14 days) replaces the refresh token mechanism.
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
  private readonly languageService = inject(LanguageService);

  /**
   * Prevents the interceptor from triggering on 401 responses during APP_INITIALIZER.
   * If there is no cookie while initialize() runs, a 401 is returned — this is expected, logout should not be triggered.
   */
  readonly #initializing = signal(false);
  readonly isInitializing = this.#initializing.asReadonly();

  /**
   * Concurrent 401 guard — prevents N simultaneous 401 responses from calling logout() N times.
   * Since the logout() endpoint is AllowAnonymous, there is no risk of an infinite loop;
   * this guard only prevents unnecessary repeated calls.
   * It is reset when login() succeeds.
   */
  readonly #loggingOut = signal(false);
  readonly isLoggingOut = this.#loggingOut.asReadonly();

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
   * Login — Calls the MapIdentityApi /login endpoint with useCookies=true.
   * Backend sets an HttpOnly cookie (response body is empty).
   * Then fetches the profile and updates SessionStore.
   */
  login(request: LoginRequest): Observable<UserProfileDto> {
    return this.apiClient.login(request, true).pipe(
      tap(() => {
        this.#loggingOut.set(false);
      }),
      switchMap(() => this.fetchCurrentUserProfile()),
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
   * If backend is unreachable, the cookie will expire in 14 days via sliding expiration.
   */
  logout(): void {
    if (this.#loggingOut()) return;
    this.#loggingOut.set(true);

    this.sessionStore.clearSession();
    this.router.navigate(['/login']);
    this.apiClient.logout().subscribe({
      error: () => {
        /* Intentional no-op: cookie expires naturally via sliding expiration */
      },
    });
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
      }),
    );
  }
}
