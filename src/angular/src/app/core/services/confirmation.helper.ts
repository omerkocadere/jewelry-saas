import { Injectable, inject, signal } from '@angular/core';
import { ConfirmationService } from 'primeng/api';
import { Observable, finalize, take } from 'rxjs';
import { PrimeNGButtonSeverity } from '../types/primeng.types';
import { MessageHelper } from './message.helper';

@Injectable({
  providedIn: 'root',
})
export class ConfirmationHelper {
  // ============ INJECTIONS ============
  private readonly confirmationService = inject(ConfirmationService);
  private readonly messageHelper = inject(MessageHelper);

  // ============ PUBLIC STATE ============
  /** Global BlockUI state - blocks entire screen during async operations */
  readonly blockUI = signal(false);

  // ============ PUBLIC METHODS ============

  /**
   * specialized confirmation for DELETE actions (Red/Danger UI).
   */
  confirmDelete(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string; onSuccess?: () => void }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Silme Onayı',
      message:
        options?.message ?? 'Bu kaydı silmek istediğinize emin misiniz? Bu işlem geri alınamaz.',
      icon: 'pi pi-exclamation-triangle',
      acceptIcon: 'pi pi-trash',
      acceptLabel: 'Sil',
      acceptSeverity: 'danger',
      operation,
      successMessage: 'Kayıt başarıyla silindi',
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
      header: options?.header ?? 'Kaldırma Onayı',
      message: options?.message ?? 'Bu kaydı kaldırmak istediğinize emin misiniz?',
      icon: 'pi pi-exclamation-triangle',
      acceptIcon: 'pi pi-minus',
      acceptLabel: 'Kaldır',
      acceptSeverity: 'danger',
      operation,
      successMessage: 'Kayıt başarıyla kaldırıldı',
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
      header: options?.header ?? 'Güncelleme Onayı',
      message: options?.message ?? 'Bu kaydı güncellemek istediğinize emin misiniz?',
      icon: 'pi pi-question-circle',
      acceptIcon: 'pi pi-check',
      acceptLabel: 'Güncelle',
      acceptSeverity: 'warn',
      operation,
      successMessage: 'Kayıt başarıyla güncellendi',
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
      header: options?.header ?? 'Oluşturma Onayı',
      message: options?.message ?? 'Bu kaydı oluşturmak istediğinize emin misiniz?',
      icon: 'pi pi-info-circle',
      acceptIcon: 'pi pi-plus',
      acceptLabel: 'Oluştur',
      acceptSeverity: 'success',
      operation,
      successMessage: 'Kayıt başarıyla oluşturuldu',
    });
  }

  /**
   * Generic confirmation for custom scenarios.
   */
  confirm(
    operation: () => Observable<unknown>,
    options?: {
      message?: string;
      header?: string;
      icon?: string;
      acceptLabel?: string;
      acceptIcon?: string;
      acceptSeverity?: PrimeNGButtonSeverity;
      successMessage?: string;
      messageHeader?: string;
      onSuccess?: () => void;
    }
  ): void {
    this.showDialog({
      header: options?.header ?? 'Onay',
      message: options?.message ?? 'İşleme devam etmek istediğinize emin misiniz?',
      icon: options?.icon ?? 'pi pi-exclamation-circle',
      acceptIcon: options?.acceptIcon ?? 'pi pi-check',
      acceptLabel: options?.acceptLabel ?? 'Onayla',
      acceptSeverity: options?.acceptSeverity ?? 'primary',
      operation,
      successMessage: options?.successMessage ?? 'İşlem başarıyla tamamlandı',
      messageHeader: options?.messageHeader,
      onSuccessCallback: options?.onSuccess,
    });
  }
  // ============ PRIVATE HELPER (DRY LOGIC) ============

  private showDialog(config: {
    header: string;
    message: string;
    icon: string;
    acceptIcon: string;
    acceptLabel: string;
    acceptSeverity: PrimeNGButtonSeverity;
    operation: () => Observable<unknown>;
    successMessage: string;
    messageHeader?: string;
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
        label: 'Vazgeç',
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
        // Activate BlockUI before operation starts
        this.blockUI.set(true);

        // execute() -> pipe(take(1)) -> subscribe()
        // take(1) guarantees completion even if the HTTP call somehow hangs open
        config
          .operation()
          .pipe(
            take(1),
            finalize(() => this.blockUI.set(false)) // Always deactivate BlockUI
          )
          .subscribe({
            next: () => {
              this.messageHelper.success(config.successMessage, config.messageHeader);
              config.onSuccessCallback?.();
            },
            error: (err: unknown) => {
              console.error('Operation error:', err);
              // Global error handler usually catches this, but we show a toaster just in case
              this.messageHelper.error('İşlem başarısız oldu. Lütfen tekrar deneyin.');
            },
          });
      },
    });
  }
}
