import { Injectable, inject } from '@angular/core';
import { SessionStore } from '../state';
import { PERMISSIONS } from '../constants/permissions';
import { ConfirmationHelper, MessageHelper } from '../services';
import { BusyStore, ErrorStore } from '../ui';
@Injectable({
  providedIn: 'root', // Singleton: Same instance everywhere
})
export class CoreContext {
  // ============ INJECTIONS (All in one package) ============

  // Services are public so components can access them
  readonly session = inject(SessionStore);
  readonly busy = inject(BusyStore);
  readonly msg = inject(MessageHelper);
  readonly error = inject(ErrorStore);
  readonly confirm = inject(ConfirmationHelper);

  // ============ CONSTANTS ============
  readonly PERMISSIONS = PERMISSIONS;

  // ============ COMPUTED SIGNALS (Instead of Getter) ============
  // Modern version of getters in BaseComponent

  // Component html'inde: core.isLoading()
  readonly isLoading = this.busy.isLoading;

  // Component html'inde: core.user()
  readonly user = this.session.user;

  // ============ HELPERS ============
  // Permission checks
  can(permission: string): boolean {
    return this.session.hasPermission(permission);
  }

  canAny(permissions: string[]): boolean {
    return this.session.hasAnyPermission(permissions);
  }
}
