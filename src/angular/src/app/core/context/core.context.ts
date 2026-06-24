import { Injectable, inject } from '@angular/core';
import { PERMISSIONS } from '../constants/permissions';
import { LanguageManager } from '../i18n';
import { BusyStore, ErrorStore, SessionStore } from '../state';
import { ConfirmDialogHelper, FileDownloadHelper, ToastHelper } from '../ui';

@Injectable({
  providedIn: 'root',
})
export class CoreContext {
  readonly session = inject(SessionStore);
  readonly busy = inject(BusyStore);
  readonly msg = inject(ToastHelper);
  readonly error = inject(ErrorStore);
  readonly confirm = inject(ConfirmDialogHelper);
  readonly fileDownload = inject(FileDownloadHelper);
  readonly language = inject(LanguageManager);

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
