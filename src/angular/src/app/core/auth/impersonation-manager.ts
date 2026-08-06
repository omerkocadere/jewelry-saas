import { inject, Service } from '@angular/core';
import { Router } from '@angular/router';
import type { UserProfileDto } from '@core/api/models';
import { ImpersonationService } from '@core/api/impersonation/impersonation.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { lastValueFrom, switchMap } from 'rxjs';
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
 * - On page refresh, AuthManager.initialize() → fetchCurrentUserProfile() restores everything.
 */
@Service()
export class ImpersonationManager {
  private readonly apiClient = inject(ImpersonationService);
  private readonly auth = inject(AuthManager);
  private readonly router = inject(Router);
  private readonly sessionStore = inject(SessionStore);
  private readonly toast = inject(ToastHelper);
  private readonly t = injectT();

  /** Whether the current session is an impersonation — derived from backend profile via SessionStore. */
  readonly isImpersonating = this.sessionStore.isImpersonating;

  /**
   * Impersonate a user (SuperAdmin only). The backend switches the cookie to them, carrying an
   * `impersonator_id` claim; the profile refetch then sets `isImpersonating` in SessionStore.
   *
   * Reports the outcome itself and returns whether it worked, which is all a caller can still act
   * on — by the time it resolves the cookie, session, other tabs and route have all moved. Both
   * user screens called this and then repeated the same two toasts; one of them did it from inside
   * `subscribe`, which is the wrong shape for a command.
   */
  async impersonate(user: UserProfileDto): Promise<boolean> {
    try {
      await lastValueFrom(
        this.apiClient
          .impersonateUser(user.id)
          .pipe(switchMap(() => this.auth.fetchCurrentUserProfile())),
      );
    } catch {
      // The error interceptor reports the failure itself; this names the action that failed.
      this.toast.error(this.t('app.impersonationFailed'));
      return false;
    }

    this.auth.broadcastSessionUpdate();
    void this.router.navigate(['/']);
    this.toast.success(this.t('app.impersonationStarted', { name: user.fullName }));
    return true;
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
