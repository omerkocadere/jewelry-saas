import { inject, Service } from '@angular/core';
import { Router } from '@angular/router';
import { ImpersonationService } from '@core/api/impersonation/impersonation.service';
import { SessionStore } from '@core/state';
import { Observable, map, switchMap, tap } from 'rxjs';
import { AuthManager } from './auth-manager';

/**
 * Impersonation Service — Cookie + Claim based, backend-driven state
 *
 * Flow:
 * 1. SuperAdmin calls impersonate(userId)
 * 2. Backend sets impersonated user cookie with impersonator_id claim
 * 3. fetchCurrentUserProfile() returns isImpersonating=true → SessionStore updates
 * 4. exitImpersonation() → backend restores SuperAdmin cookie (reads impersonator_id from claim)
 * 5. fetchCurrentUserProfile() returns isImpersonating=false → SessionStore updates
 *
 * State management:
 * - No sessionStorage or client-side state duplication.
 * - isImpersonating and user metadata are derived from SessionStore (single source of truth).
 * - On page refresh, AuthService.initialize() → fetchCurrentUserProfile() restores everything.
 */
@Service()
export class ImpersonationManager {
  private readonly apiClient = inject(ImpersonationService);
  private readonly auth = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);

  /** Whether the current session is an impersonation — derived from backend profile via SessionStore. */
  readonly isImpersonating = this.sessionStore.isImpersonating;

  /**
   * Impersonate a user (SuperAdmin only).
   * Backend switches the cookie to the impersonated user (with impersonator_id claim).
   * Then fetches the updated profile which sets isImpersonating=true in SessionStore.
   */
  impersonate(userId: number): Observable<void> {
    return this.apiClient.impersonateUser(userId).pipe(
      switchMap(() => this.auth.fetchCurrentUserProfile()),
      tap(() => {
        this.auth.broadcastSessionUpdate();
        void this.router.navigate(['/']);
      }),
      map(() => void 0),
    );
  }

  /**
   * Exit impersonation and restore SuperAdmin session.
   * Backend reads impersonator_id claim and switches cookie back to SuperAdmin.
   * Then fetches the updated profile which sets isImpersonating=false in SessionStore.
   */
  exitImpersonation(): void {
    this.apiClient
      .exitImpersonation()
      .pipe(switchMap(() => this.auth.fetchCurrentUserProfile()))
      .subscribe({
        next: () => {
          this.auth.broadcastSessionUpdate();
          void this.router.navigate(['/platform/tenants']);
        },
        error: () => {
          this.auth.logout();
        },
      });
  }
}
