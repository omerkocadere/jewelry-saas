import { Injectable, computed, inject, signal } from '@angular/core';
import { LanguageService, injectT } from '@core/i18n';
import { PrimeNGButtonSeverity, PrimeNGDecorativeLineSeverity } from '@shared/types/primeng.types';
import { Observable, finalize, take } from 'rxjs';
import { ToastHelper } from './toast.helper';

interface ConfirmationConfig {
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
  /** When set, user must type this phrase (case-insensitive) to enable the accept button. */
  confirmPhrase?: string;
}

/** Options for actions that support an onSuccess callback (delete, remove). */
interface ConfirmActionOptions {
  header?: string;
  message?: string;
  onSuccess?: () => void;
  /** When set, user must type this phrase (case-insensitive) to enable the accept button. */
  confirmPhrase?: string;
  /** Override the default success toast message. */
  successMessage?: string;
}

/** Options for actions without an onSuccess callback (update, create). */
interface ConfirmBasicOptions {
  header?: string;
  message?: string;
}

@Injectable({
  providedIn: 'root',
})
export class ConfirmDialogHelper {
  // ============ INJECTIONS ============
  private readonly toastHelper = inject(ToastHelper);
  private readonly languageService = inject(LanguageService);
  readonly #t = injectT();

  // ============ PRIVATE STATE ============
  readonly #visible = signal(false);
  readonly #loading = signal(false);
  readonly #config = signal<ConfirmationConfig | null>(null);
  readonly #confirmPhraseInput = signal('');

  // ============ PUBLIC READ-ONLY SIGNALS ============
  readonly visible = this.#visible.asReadonly();
  readonly loading = this.#loading.asReadonly();
  readonly config = this.#config.asReadonly();
  readonly confirmPhraseInput = this.#confirmPhraseInput.asReadonly();

  /** True when no confirmPhrase is required, or the user's input matches it (case-insensitive, accent-sensitive). */
  readonly canAccept = computed(() => {
    const phrase = this.#config()?.confirmPhrase;
    if (!phrase) return true;
    return (
      this.#confirmPhraseInput()
        .trim()
        .localeCompare(phrase, this.languageService.currentLang(), { sensitivity: 'accent' }) === 0
    );
  });

  // ============ PUBLIC METHODS ============

  /** Specialized confirmation for DELETE actions (Red/Danger UI). */
  confirmDelete(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.showDialog({
      header: options?.header ?? this.#t('confirm.deleteTitle'),
      message: options?.message ?? this.#t('confirm.deleteMessage'),
      severity: 'error',
      acceptLabel: this.#t('confirm.deleteButton'),
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: options?.successMessage ?? this.#t('confirm.deleteSuccess'),
      operation,
      onSuccess: options?.onSuccess,
      confirmPhrase: options?.confirmPhrase,
    });
  }

  /** Specialized confirmation for REMOVE/UNLINK actions (Red/Danger UI). */
  confirmRemove(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.showDialog({
      header: options?.header ?? this.#t('confirm.removeTitle'),
      message: options?.message ?? this.#t('confirm.removeMessage'),
      severity: 'error',
      acceptLabel: this.#t('confirm.removeButton'),
      acceptIcon: 'pi pi-minus',
      acceptSeverity: 'danger',
      successMessage: options?.successMessage ?? this.#t('confirm.removeSuccess'),
      operation,
      onSuccess: options?.onSuccess,
      confirmPhrase: options?.confirmPhrase,
    });
  }

  /** Specialized confirmation for UPDATE/EDIT actions (Orange/Warning UI). */
  confirmUpdate(operation: () => Observable<unknown>, options?: ConfirmBasicOptions): void {
    this.showDialog({
      header: options?.header ?? this.#t('confirm.updateTitle'),
      message: options?.message ?? this.#t('confirm.updateMessage'),
      severity: 'warn',
      acceptLabel: this.#t('confirm.updateButton'),
      acceptIcon: 'pi pi-check',
      acceptSeverity: 'warn',
      successMessage: this.#t('confirm.updateSuccess'),
      operation,
    });
  }

  /** Specialized confirmation for CREATE actions (Blue/Info UI). */
  confirmCreate(operation: () => Observable<unknown>, options?: ConfirmBasicOptions): void {
    this.showDialog({
      header: options?.header ?? this.#t('confirm.createTitle'),
      message: options?.message ?? this.#t('confirm.createMessage'),
      severity: 'info',
      acceptLabel: this.#t('confirm.createButton'),
      acceptIcon: 'pi pi-plus',
      acceptSeverity: 'success',
      successMessage: this.#t('confirm.createSuccess'),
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
      header: options?.header ?? this.#t('confirm.updateTitle'),
      message: options?.message ?? this.#t('confirm.updateMessage'),
      severity: options?.severity ?? 'warn',
      acceptLabel: options?.acceptLabel ?? this.#t('common.confirm'),
      acceptIcon: options?.acceptIcon ?? 'pi pi-check',
      acceptSeverity: options?.acceptSeverity ?? 'primary',
      successMessage: options?.successMessage ?? this.#t('confirm.createSuccess'),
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
    if (!currentConfig || this.#loading() || !this.canAccept()) return;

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
          this.#confirmPhraseInput.set('');
          this.toastHelper.success(currentConfig.successMessage, currentConfig.messageHeader);
          currentConfig.onSuccess?.();
        },
        error: () => {
          // Dialog stays open so the user can retry.
          // Error toasts are already shown by the global error interceptor — do not duplicate.
          // this.toastHelper.error(this.#t('errors.general'));
        },
      });
  }

  /** Called when user clicks the reject button. */
  onReject(): void {
    if (this.#loading()) return;
    this.#confirmPhraseInput.set('');
    this.#visible.set(false);
  }

  /** Called from the template input event for type-to-confirm. */
  setConfirmPhraseInput(value: string): void {
    this.#confirmPhraseInput.set(value);
  }

  // ============ PRIVATE ============

  private showDialog(config: ConfirmationConfig): void {
    this.#config.set(config);
    this.#confirmPhraseInput.set('');
    this.#visible.set(true);
  }
}
