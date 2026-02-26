import { Injectable, inject, signal } from '@angular/core';
import { PrimeNGButtonSeverity, PrimeNGDecorativeLineSeverity } from '@shared/types/primeng.types';
import { Observable, finalize, take } from 'rxjs';
import { ToastHelper } from './toast.helper';

type ConfirmationConfig = {
  // Required: dialog display
  header: string;
  message: string;
  severity: PrimeNGDecorativeLineSeverity;
  // Required: accept button
  acceptLabel: string;
  acceptIcon: string;
  acceptSeverity: PrimeNGButtonSeverity;
  // Required: feedback & action
  successMessage: string;
  operation: () => Observable<unknown>;
  // Optional: overrides
  icon?: string;
  messageHeader?: string;
  onSuccess?: () => void;
};

/** Options for actions that support an onSuccess callback (delete, remove). */
type ConfirmActionOptions = {
  header?: string;
  message?: string;
  onSuccess?: () => void;
};

/** Options for actions without an onSuccess callback (update, create). */
type ConfirmBasicOptions = {
  header?: string;
  message?: string;
};

@Injectable({
  providedIn: 'root',
})
export class ConfirmDialogHelper {
  // ============ INJECTIONS ============
  private readonly toastHelper = inject(ToastHelper);

  // ============ PRIVATE STATE ============
  readonly #visible = signal(false);
  readonly #loading = signal(false);
  readonly #config = signal<ConfirmationConfig | null>(null);

  // ============ PUBLIC READ-ONLY SIGNALS ============
  readonly visible = this.#visible.asReadonly();
  readonly loading = this.#loading.asReadonly();
  readonly config = this.#config.asReadonly();

  // ============ PUBLIC METHODS ============

  /** Specialized confirmation for DELETE actions (Red/Danger UI). */
  confirmDelete(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.showDialog({
      header: options?.header ?? 'Silme Onayı',
      message:
        options?.message ?? 'Bu kaydı silmek istediğinize emin misiniz? Bu işlem geri alınamaz.',
      severity: 'error',
      acceptLabel: 'Sil',
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: 'Kayıt başarıyla silindi',
      operation,
      onSuccess: options?.onSuccess,
    });
  }

  /** Specialized confirmation for REMOVE/UNLINK actions (Red/Danger UI). */
  confirmRemove(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.showDialog({
      header: options?.header ?? 'Kaldırma Onayı',
      message: options?.message ?? 'Bu kaydı kaldırmak istediğinize emin misiniz?',
      severity: 'error',
      acceptLabel: 'Kaldır',
      acceptIcon: 'pi pi-minus',
      acceptSeverity: 'danger',
      successMessage: 'Kayıt başarıyla kaldırıldı',
      operation,
      onSuccess: options?.onSuccess,
    });
  }

  /** Specialized confirmation for UPDATE/EDIT actions (Orange/Warning UI). */
  confirmUpdate(operation: () => Observable<unknown>, options?: ConfirmBasicOptions): void {
    this.showDialog({
      header: options?.header ?? 'Güncelleme Onayı',
      message: options?.message ?? 'Bu kaydı güncellemek istediğinize emin misiniz?',
      severity: 'warn',
      acceptLabel: 'Güncelle',
      acceptIcon: 'pi pi-check',
      acceptSeverity: 'warn',
      successMessage: 'Kayıt başarıyla güncellendi',
      operation,
    });
  }

  /** Specialized confirmation for CREATE actions (Blue/Info UI). */
  confirmCreate(operation: () => Observable<unknown>, options?: ConfirmBasicOptions): void {
    this.showDialog({
      header: options?.header ?? 'Oluşturma Onayı',
      message: options?.message ?? 'Bu kaydı oluşturmak istediğinize emin misiniz?',
      severity: 'info',
      acceptLabel: 'Oluştur',
      acceptIcon: 'pi pi-plus',
      acceptSeverity: 'success',
      successMessage: 'Kayıt başarıyla oluşturuldu',
      operation,
    });
  }

  /** Generic confirmation for custom scenarios. */
  confirmAction(
    operation: () => Observable<unknown>,
    options?: {
      header?: string;
      message?: string;
      severity?: PrimeNGDecorativeLineSeverity;
      acceptLabel?: string;
      acceptIcon?: string;
      acceptSeverity?: PrimeNGButtonSeverity;
      successMessage?: string;
      icon?: string;
      messageHeader?: string;
      onSuccess?: () => void;
    },
  ): void {
    this.showDialog({
      header: options?.header ?? 'Onay',
      message: options?.message ?? 'İşleme devam etmek istediğinize emin misiniz?',
      severity: options?.severity ?? 'warn',
      acceptLabel: options?.acceptLabel ?? 'Onayla',
      acceptIcon: options?.acceptIcon ?? 'pi pi-check',
      acceptSeverity: options?.acceptSeverity ?? 'primary',
      successMessage: options?.successMessage ?? 'İşlem başarıyla tamamlandı',
      operation,
      icon: options?.icon,
      messageHeader: options?.messageHeader,
      onSuccess: options?.onSuccess,
    });
  }

  // ============ DIALOG EVENT HANDLERS ============

  /** Called when user clicks the accept button. */
  onAccept(): void {
    const currentConfig = this.#config();
    if (!currentConfig || this.#loading()) return;

    this.#loading.set(true);

    // take(1) ensures the subscription completes after the first emission.
    // Defensive: operation() is typed as Observable<unknown> and may not always
    // be an HttpClient call — it could be any stream (Subject, timer, etc.).
    currentConfig
      .operation()
      .pipe(
        take(1),
        finalize(() => this.#loading.set(false)),
      )
      .subscribe({
        next: () => {
          this.#visible.set(false);
          this.toastHelper.success(currentConfig.successMessage, currentConfig.messageHeader);
          currentConfig.onSuccess?.();
        },
        error: () => {
          // Dialog stays open so the user can retry.
          this.toastHelper.error('İşlem başarısız oldu. Lütfen tekrar deneyin.');
        },
      });
  }

  /** Called when user clicks the reject button. */
  onReject(): void {
    if (this.#loading()) return;
    this.#visible.set(false);
  }

  // ============ PRIVATE ============

  private showDialog(config: ConfirmationConfig): void {
    this.#config.set(config);
    this.#visible.set(true);
  }
}
