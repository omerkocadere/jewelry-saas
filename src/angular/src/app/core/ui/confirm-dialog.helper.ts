import { computed, inject, signal, Service } from '@angular/core';
import { LanguageManager, injectT } from '@core/i18n';
import { Observable, finalize, of, take } from 'rxjs';
import { ToastHelper } from './toast.helper';
import { ButtonSeverity } from 'primeng/types/button';
import type { AlertSeverity } from '@core/constants';

interface ConfirmationConfig {
  // Required: dialog display
  header: string;
  message: string;
  severity: AlertSeverity;
  // Required: accept button
  acceptLabel: string;
  acceptIcon: string;
  acceptSeverity: ButtonSeverity;
  // Required: reject button
  rejectLabel: string;
  // Required: action; the toast only when there is one to say
  /** Toasted when the operation succeeds; none for a question whose caller says what came of it ({@link ConfirmDialogHelper.ask}). */
  successMessage?: string;
  /** Handed what was typed into the reason box — `null` when there is none, or it was left empty. */
  operation: (reason: string | null) => Observable<unknown>;
  // Optional: overrides
  icon?: string;
  messageHeader?: string;
  onSuccess?: () => void;
  /** Closed without the operation succeeding — Cancel, the X, Escape, Back. */
  onDismiss?: () => void;
  /** When set, user must type this phrase (case-insensitive) to enable the accept button. */
  confirmPhrase?: string;
  /** When set, the dialog asks why under its message. Answering is optional. */
  reason?: ConfirmReason;
}

/**
 * The "why" a confirm dialog may ask for beside its question — what a cancellation writes onto the
 * lines that reverse it.
 */
export interface ConfirmReason {
  /** Names the box. It is optional to fill, and the label is where that is said. */
  label: string;
  /** The most the server takes; the box stops there rather than let a save be refused for it. */
  maxLength: number;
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
  /** Override the accept button's label — naming what goes ("Müşteriyi sil"). */
  acceptLabel?: string;
}

/** Options for {@link ConfirmDialogHelper.confirmAction}. Text is required — a fully custom
 * scenario has no generic default to fall back to. */
interface ConfirmCustomOptions {
  header: string;
  message: string;
  successMessage: string;
  severity?: AlertSeverity;
  acceptLabel?: string;
  acceptIcon?: string;
  acceptSeverity?: ButtonSeverity;
  icon?: string;
  messageHeader?: string;
  onSuccess?: () => void;
  /**
   * The dialog closed without the operation succeeding, however it was closed. For a control that
   * moved before it asked — a select button — and has to go back.
   */
  onDismiss?: () => void;
}

/** Options for {@link ConfirmDialogHelper.ask}: a question, with nothing behind it to send. */
interface ConfirmAskOptions {
  header: string;
  message: string;
  acceptLabel?: string;
}

/** Options for {@link ConfirmDialogHelper.confirmCancel}: the words are the caller's, the look is not. */
interface ConfirmCancelOptions {
  header: string;
  message: string;
  successMessage: string;
  /** The accept button, naming what is taken back — "Fişi iptal et". */
  acceptLabel: string;
  onSuccess?: () => void;
  /**
   * Asks why it is being taken back, in a box under the message. Optional to answer: whatever is
   * typed reaches the operation trimmed, and an empty box reaches it as `null`.
   */
  reason?: ConfirmReason;
}

@Service()
export class ConfirmDialogHelper {
  // ============ INJECTIONS ============
  private readonly toastHelper = inject(ToastHelper);
  private readonly language = inject(LanguageManager);
  readonly #t = injectT();

  // ============ PRIVATE STATE ============
  readonly #loading = signal(false);
  readonly #config = signal<ConfirmationConfig | null>(null);
  readonly #confirmPhraseInput = signal('');
  readonly #reasonInput = signal('');

  /**
   * PrimeNG's Dialog declares `visible` as a `model()` and writes to it itself (Escape, the X, Back),
   * so the template hands every such write to {@link onVisibleChange}. Otherwise the two drift apart
   * permanently — the helper keeps believing the dialog is open, and its next show() sets an already
   * true signal, which changes nothing and never reopens it.
   */
  readonly #visible = signal(false);

  // ============ PUBLIC READ-ONLY SIGNALS ============
  readonly visible = this.#visible.asReadonly();
  readonly loading = this.#loading.asReadonly();
  readonly config = this.#config.asReadonly();
  readonly confirmPhraseInput = this.#confirmPhraseInput.asReadonly();
  readonly reasonInput = this.#reasonInput.asReadonly();

  /** True when no confirmPhrase is required, or the user's input matches it (case-insensitive, accent-sensitive). */
  readonly canAccept = computed(() => {
    const phrase = this.#config()?.confirmPhrase;
    if (!phrase) return true;
    return (
      this.#confirmPhraseInput()
        .trim()
        .localeCompare(phrase, this.language.currentLang(), { sensitivity: 'accent' }) === 0
    );
  });

  // ============ PUBLIC METHODS ============

  /** Specialized confirmation for DELETE actions (Red/Danger UI). */
  confirmDelete(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.confirmDestructive('delete', 'pi pi-trash', operation, options);
  }

  /** Specialized confirmation for REMOVE/UNLINK actions (Red/Danger UI). */
  confirmRemove(operation: () => Observable<unknown>, options?: ConfirmActionOptions): void {
    this.confirmDestructive('remove', 'pi pi-minus', operation, options);
  }

  /**
   * Specialized confirmation for taking something back — a fiş, a hand-typed entry, a transfer, a
   * scan (Red/Danger UI).
   *
   * The reject button says "Vazgeç", not "İptal": "İptal" beside "İptal et" asks the jeweler which
   * one cancels.
   *
   * With {@link ConfirmCancelOptions.reason} it also asks why, and hands the answer to `operation`
   * — the cancel endpoints take one, and it is what the reversing lines are described by.
   */
  confirmCancel(
    operation: (reason: string | null) => Observable<unknown>,
    options: ConfirmCancelOptions,
  ): void {
    this.showDialog({
      header: options.header,
      message: options.message,
      successMessage: options.successMessage,
      severity: 'error',
      acceptLabel: options.acceptLabel,
      acceptIcon: 'pi pi-times-circle',
      acceptSeverity: 'danger',
      rejectLabel: this.#t('confirm.keepIt'),
      onSuccess: options.onSuccess,
      reason: options.reason,
      operation,
    });
  }

  /**
   * Generic confirmation for custom scenarios.
   *
   * Defaults are applied per field rather than by spreading `...options` over them: every optional
   * field spreads as `undefined` when a caller passes one conditionally (`severity: isDestructive ?
   * 'error' : undefined`), which silently erases the default and still type-checks, leaving the
   * dialog with no accent.
   */
  confirmAction(operation: () => Observable<unknown>, options: ConfirmCustomOptions): void {
    this.showDialog({
      header: options.header,
      message: options.message,
      successMessage: options.successMessage,
      severity: options.severity ?? 'warn',
      acceptLabel: options.acceptLabel ?? this.#t('common.confirm'),
      acceptIcon: options.acceptIcon ?? 'pi pi-check',
      acceptSeverity: options.acceptSeverity ?? 'primary',
      rejectLabel: this.#t('common.cancel'),
      icon: options.icon,
      messageHeader: options.messageHeader,
      onSuccess: options.onSuccess,
      onDismiss: options.onDismiss,
      operation,
    });
  }

  /**
   * A question with nothing behind it to send: true on accept, false however it is closed otherwise, and no toast. For
   * a form that sends its save itself — through `submitToApi`, so a refusal lands on its fields — and needs only the
   * user's yes first.
   */
  ask(options: ConfirmAskOptions): Promise<boolean> {
    return new Promise((resolve) =>
      this.showDialog({
        header: options.header,
        message: options.message,
        severity: 'warn',
        acceptLabel: options.acceptLabel ?? this.#t('common.confirm'),
        acceptIcon: 'pi pi-check',
        acceptSeverity: 'primary',
        rejectLabel: this.#t('common.cancel'),
        operation: () => of(null),
        onSuccess: () => resolve(true),
        onDismiss: () => resolve(false),
      }),
    );
  }

  // ============ DIALOG EVENT HANDLERS ============

  /** Called when user clicks the accept button. */
  onAccept(): void {
    const currentConfig = this.#config();
    if (!currentConfig || this.#loading() || !this.canAccept()) return;

    this.#loading.set(true);

    // Only a dialog that asked for a reason passes one on: the box is not drawn otherwise, so
    // whatever the signal holds was typed for another question.
    const reason = currentConfig.reason ? this.#reasonInput().trim() || null : null;

    // take(1) ensures the subscription completes after the first emission.
    // Defensive: operation() is typed as Observable<unknown> and may not always
    // be an HttpClient call — it could be any stream (Subject, timer, etc.).
    currentConfig
      .operation(reason)
      .pipe(
        take(1),
        finalize(() => this.#loading.set(false)),
      )
      .subscribe({
        next: () => {
          this.#visible.set(false);
          this.#confirmPhraseInput.set('');
          this.#reasonInput.set('');
          if (currentConfig.successMessage)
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
    this.dismiss();
  }

  /**
   * The dialog's own exits — the X, Escape, Back — close it by writing `visible`; they are a refusal
   * like the Cancel button and go the same way. A success closes it from `onAccept` instead.
   */
  onVisibleChange(visible: boolean): void {
    if (visible) this.#visible.set(true);
    else if (this.#visible()) this.dismiss();
  }

  /** Called from the template input event for type-to-confirm. */
  setConfirmPhraseInput(value: string): void {
    this.#confirmPhraseInput.set(value);
  }

  /** Called from the template input event of the reason box. */
  setReasonInput(value: string): void {
    this.#reasonInput.set(value);
  }

  // ============ PRIVATE ============

  private dismiss(): void {
    this.#confirmPhraseInput.set('');
    this.#reasonInput.set('');
    this.#visible.set(false);
    this.#config()?.onDismiss?.();
  }

  /**
   * Delete and remove are the same danger dialog under two names — the wording and the accept icon
   * are all that differ, so they share one body rather than drifting as two copies.
   */
  private confirmDestructive(
    kind: 'delete' | 'remove',
    acceptIcon: string,
    operation: () => Observable<unknown>,
    options?: ConfirmActionOptions,
  ): void {
    this.showDialog({
      header: options?.header ?? this.#t(`confirm.${kind}Title`),
      message: options?.message ?? this.#t(`confirm.${kind}Message`),
      severity: 'error',
      acceptLabel: options?.acceptLabel ?? this.#t(`confirm.${kind}Button`),
      acceptIcon,
      acceptSeverity: 'danger',
      rejectLabel: this.#t('common.cancel'),
      successMessage: options?.successMessage ?? this.#t(`confirm.${kind}Success`),
      operation,
      onSuccess: options?.onSuccess,
      confirmPhrase: options?.confirmPhrase,
    });
  }

  private showDialog(config: ConfirmationConfig): void {
    this.#config.set(config);
    this.#confirmPhraseInput.set('');
    this.#reasonInput.set('');
    this.#visible.set(true);
  }
}
