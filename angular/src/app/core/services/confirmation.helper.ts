import { Injectable, inject } from '@angular/core';
import { ConfirmationService } from 'primeng/api';
import { Observable, take } from 'rxjs';
import { MessageHelper } from './message.helper';

@Injectable({
  providedIn: 'root',
})
export class ConfirmationHelper {
  // ============ INJECTIONS ============
  private readonly confirmationService = inject(ConfirmationService);
  private readonly messageHelper = inject(MessageHelper);

  // ============ PUBLIC METHODS ============

  /**
   * specialized confirmation for DELETE actions (Red/Danger UI).
   */
  confirmDelete(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string; onSuccess?: () => void }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Confirm Deletion',
      message:
        options?.message ??
        'Are you sure you want to delete this item? This action cannot be undone.',
      icon: 'pi pi-exclamation-triangle',
      acceptIcon: 'pi pi-trash',
      acceptLabel: 'Delete',
      acceptSeverity: 'danger',
      operation,
      successMessage: 'Item deleted successfully',
      onSuccessCallback: options?.onSuccess,
    });
  }

  /**
   * Specialized confirmation for REMOVE/UNLINK actions (Red/Danger UI).
   * Slightly softer than Delete.
   */
  confirmRemove(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Confirm Removal',
      message: options?.message ?? 'Are you sure you want to remove this item?',
      icon: 'pi pi-exclamation-triangle',
      acceptIcon: 'pi pi-minus',
      acceptLabel: 'Remove',
      acceptSeverity: 'danger',
      operation,
      successMessage: 'Item removed successfully',
    });
  }

  /**
   * Specialized confirmation for UPDATE/EDIT actions (Orange/Warning UI).
   */
  confirmUpdate(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Confirm Update',
      message: options?.message ?? 'Are you sure you want to update this item?',
      icon: 'pi pi-question-circle',
      acceptIcon: 'pi pi-check',
      acceptLabel: 'Update',
      acceptSeverity: 'warn',
      operation,
      successMessage: 'Item updated successfully',
    });
  }

  /**
   * Specialized confirmation for CREATE actions (Green/Success UI).
   */
  confirmCreate(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Confirm Creation',
      message: options?.message ?? 'Are you sure you want to create this item?',
      icon: 'pi pi-info-circle',
      acceptIcon: 'pi pi-plus',
      acceptLabel: 'Create',
      acceptSeverity: 'success',
      operation,
      successMessage: 'Item created successfully',
    });
  }

  /**
   * Generic confirmation for custom scenarios.
   */
  confirm(options: {
    header?: string;
    message?: string;
    icon?: string;
    acceptLabel?: string;
    acceptIcon?: string;
    // Senin yazdığın type definition (En doğrusu bu)
    acceptSeverity?:
      | 'primary'
      | 'secondary'
      | 'success'
      | 'info'
      | 'warn'
      | 'danger'
      | 'help'
      | 'contrast';
    rejectLabel?: string;
    rejectIcon?: string;
    accept?: () => void;
    reject?: () => void;
  }): void {
    this.confirmationService.confirm({
      header: options.header ?? 'Confirmation',
      message: options.message ?? 'Please confirm to proceed.',
      icon: options.icon ?? 'pi pi-exclamation-circle',

      rejectIcon: options.rejectIcon ?? 'pi pi-times',
      acceptIcon: options.acceptIcon ?? 'pi pi-check',

      accept: options.accept,
      reject: options.reject,

      rejectButtonProps: {
        label: options.rejectLabel ?? 'Cancel',
        variant: 'outlined',
        severity: 'secondary',
        size: 'small',
      },

      acceptButtonProps: {
        label: options.acceptLabel ?? 'Confirm',
        severity: options.acceptSeverity ?? 'primary',
        size: 'small',
      },
    });
  }
  // ============ PRIVATE HELPER (DRY LOGIC) ============

  private showDialog(config: {
    header: string;
    message: string;
    icon: string;
    acceptIcon: string;
    acceptLabel: string;
    acceptSeverity: 'danger' | 'warn' | 'success' | 'info' | 'primary';
    operation: () => Observable<unknown>;
    successMessage: string;
    onSuccessCallback?: () => void;
  }): void {
    this.confirmationService.confirm({
      header: config.header,
      message: config.message,
      icon: config.icon,
      rejectIcon: 'pi pi-times',
      acceptIcon: config.acceptIcon,

      // Button Configurations
      rejectButtonProps: {
        label: 'Cancel',
        icon: 'pi pi-times',
        variant: 'outlined',
        severity: 'secondary',
        size: 'small',
      },
      acceptButtonProps: {
        label: config.acceptLabel,
        icon: config.acceptIcon,
        severity: config.acceptSeverity,
        size: 'small',
      },

      // Logic Execution
      accept: () => {
        // execute() -> pipe(take(1)) -> subscribe()
        // take(1) guarantees completion even if the HTTP call somehow hangs open
        config
          .operation()
          .pipe(take(1))
          .subscribe({
            next: () => {
              this.messageHelper.success(config.successMessage);
              config.onSuccessCallback?.();
            },
            error: (err: unknown) => {
              console.error(`Error in ${config.header}:`, err);
              // Global error handler usually catches this, but we show a toaster just in case
              this.messageHelper.error('Operation failed. Please try again.');
            },
          });
      },
    });
  }
}
