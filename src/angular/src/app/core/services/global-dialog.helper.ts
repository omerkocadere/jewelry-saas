import { Injectable, signal } from '@angular/core';
import { PrimeNGDecorativeLineSeverity } from '@shared/types/primeng.types';

@Injectable({
  providedIn: 'root',
})
export class GlobalDialogHelper {
  // ============ STATE ============
  // Private signals to protect state integrity
  readonly #visible = signal(false);
  readonly #header = signal('');
  readonly #message = signal('');
  readonly #severity = signal<PrimeNGDecorativeLineSeverity>('error');

  // ============ PUBLIC READONLY SIGNALS ============
  // Components listen to these
  readonly visible = this.#visible.asReadonly();
  readonly header = this.#header.asReadonly();
  readonly message = this.#message.asReadonly();
  readonly severity = this.#severity.asReadonly();

  // ============ ACTIONS ============

  /**
   * Shows the global dialog.
   * Default severity is 'error' if not provided.
   */
  show(header: string, message: string, severity: PrimeNGDecorativeLineSeverity = 'error'): void {
    this.#header.set(header);
    this.#message.set(message);
    this.#severity.set(severity);
    this.#visible.set(true);
  }

  /**
   * Helper specifically for errors (Shortcut)
   */
  showError(header: string, message: string): void {
    this.show(header, message, 'error');
  }

  /**
   * Closes the dialog and resets state
   */
  close(): void {
    this.#visible.set(false);
    // Clear data after closing to prevent flickering on next open
    this.#header.set('');
    this.#message.set('');
    this.#severity.set('error');
  }
}
