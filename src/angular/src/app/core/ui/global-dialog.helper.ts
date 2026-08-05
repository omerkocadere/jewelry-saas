import { signal, Service } from '@angular/core';
import type { AlertSeverity } from '@shared/constants/alert-severity.constants';

@Service()
export class GlobalDialogHelper {
  // ============ STATE ============
  // Content is private so only show() can compose it. Visibility is deliberately writable: PrimeNG's
  // Dialog declares `visible` as a `model()` and writes to it on Escape, so a template must be able
  // to bind `[(visible)]` — the idiom used at 41 other dialogs here. A readonly signal would force
  // every consumer to hand-sync, and any that forgot would leave the dialog permanently unopenable.
  readonly visible = signal(false);
  readonly #header = signal('');
  readonly #message = signal('');
  readonly #severity = signal<AlertSeverity>('error');

  // ============ PUBLIC READONLY SIGNALS ============
  // Components listen to these
  readonly header = this.#header.asReadonly();
  readonly message = this.#message.asReadonly();
  readonly severity = this.#severity.asReadonly();

  // ============ ACTIONS ============

  /**
   * Shows the global dialog.
   * Default severity is 'error' if not provided.
   */
  show(header: string, message: string, severity: AlertSeverity = 'error'): void {
    this.#header.set(header);
    this.#message.set(message);
    this.#severity.set(severity);
    this.visible.set(true);
  }

  /**
   * Helper specifically for errors (Shortcut)
   */
  showError(header: string, message: string): void {
    this.show(header, message, 'error');
  }

  /**
   * Hides the dialog. The content is deliberately left in place: the dialog stays mounted through
   * its leave animation, so clearing it here blanks the text and flips the accent bar to red mid
   * fade-out. Nothing reads the content while hidden, and show() overwrites all of it before the
   * next open, so there is nothing to reset.
   */
  close(): void {
    this.visible.set(false);
  }
}
