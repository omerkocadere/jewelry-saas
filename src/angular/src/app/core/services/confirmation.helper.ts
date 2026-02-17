import { Injectable, inject, signal } from '@angular/core';
import { PrimeNGButtonSeverity, PrimeNGDecorativeLineSeverity } from '@shared/types/primeng.types';
import { Observable, finalize, take } from 'rxjs';
import { MessageHelper } from './message.helper';

type ConfirmationConfig = {
  header: string;
  message: string;
  icon: string;
  severity: PrimeNGDecorativeLineSeverity;
  acceptLabel: string;
  acceptIcon: string;
  acceptSeverity: PrimeNGButtonSeverity;
  operation: () => Observable<unknown>;
  successMessage: string;
  messageHeader?: string;
  onSuccessCallback?: () => void;
};

@Injectable({
  providedIn: 'root',
})
export class ConfirmationHelper {
  // ============ INJECTIONS ============
  private readonly messageHelper = inject(MessageHelper);

  // ============ PUBLIC STATE (SIGNALS) ============
  /** Dialog visibility - manual control */
  readonly visible = signal(false);

  /** Loading state for dialog buttons */
  readonly loading = signal(false);

  /** Current confirmation config - Signal for reactive access */
  readonly config = signal<ConfirmationConfig | null>(null);

  // ============ PUBLIC METHODS ============

  /**
   * specialized confirmation for DELETE actions (Red/Danger UI).
   */
  confirmDelete(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string; onSuccess?: () => void },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Silme Onayı',
      message:
        options?.message ?? 'Bu kaydı silmek istediğinize emin misiniz? Bu işlem geri alınamaz.',
      icon: 'pi pi-exclamation-triangle',
      severity: 'error',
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
    options?: { message?: string; header?: string; onSuccess?: () => void },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Kaldırma Onayı',
      message: options?.message ?? 'Bu kaydı kaldırmak istediğinize emin misiniz?',
      icon: 'pi pi-exclamation-triangle',
      severity: 'error',
      acceptIcon: 'pi pi-minus',
      acceptLabel: 'Kaldır',
      acceptSeverity: 'danger',
      operation,
      successMessage: 'Kayıt başarıyla kaldırıldı',
      onSuccessCallback: options?.onSuccess,
    });
  }

  /**
   * Specialized confirmation for UPDATE/EDIT actions (Orange/Warning UI).
   */
  confirmUpdate(
    operation: () => Observable<unknown>,
    options?: { message?: string; header?: string },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Güncelleme Onayı',
      message: options?.message ?? 'Bu kaydı güncellemek istediğinize emin misiniz?',
      icon: 'pi pi-question-circle',
      severity: 'warn',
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
    options?: { message?: string; header?: string },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Oluşturma Onayı',
      message: options?.message ?? 'Bu kaydı oluşturmak istediğinize emin misiniz?',
      icon: 'pi pi-info-circle',
      severity: 'info',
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
      severity?: PrimeNGDecorativeLineSeverity;
      acceptLabel?: string;
      acceptIcon?: string;
      acceptSeverity?: PrimeNGButtonSeverity;
      successMessage?: string;
      messageHeader?: string;
      onSuccess?: () => void;
    },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Onay',
      message: options?.message ?? 'İşleme devam etmek istediğinize emin misiniz?',
      icon: options?.icon ?? 'pi pi-exclamation-circle',
      severity: options?.severity ?? 'error',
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

  private showDialog(config: ConfirmationConfig): void {
    this.config.set(config);
    this.visible.set(true);
  }

  /** Called when user clicks accept button in dialog */
  onAccept(): void {
    const currentConfig = this.config();
    if (!currentConfig || this.loading()) return;

    this.loading.set(true);

    // execute() -> pipe(take(1)) -> subscribe()
    // take(1) guarantees completion even if the HTTP call somehow hangs open
    currentConfig
      .operation()
      .pipe(
        take(1),
        finalize(() => this.loading.set(false)),
      )
      .subscribe({
        next: () => {
          this.visible.set(false); // Close dialog
          this.messageHelper.success(currentConfig.successMessage, currentConfig.messageHeader);
          currentConfig.onSuccessCallback?.();
        },
        error: (err: unknown) => {
          console.error('Operation error:', err);
          // Dialog stays open for retry
          //this.messageHelper.error('İşlem başarısız oldu. Lütfen tekrar deneyin.');
        },
      });
  }

  /** Called when user clicks reject button in dialog */
  onReject(): void {
    if (this.loading()) return; // Prevent close during operation
    this.visible.set(false);
  }
}
