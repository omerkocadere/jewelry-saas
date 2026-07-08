import { DOCUMENT } from '@angular/common';
import { inject, Injectable } from '@angular/core';

// localStorage key for the AI Studio showcase's "don't show again" preference. Only the footer checkbox
// writes this — auto-opening the modal never touches it.
const STORAGE_KEY = 'kuyumsmart.aiStudio.showcaseDismissed';

/** Persists whether the user ticked "don't show again" on the AI Studio before/after showcase (per browser).
 *  This is the only signal that suppresses the auto-open — merely having seen the modal is irrelevant.
 *  SSR-safe localStorage access, mirroring LanguageManager's pattern. */
@Injectable({ providedIn: 'root' })
export class ShowcaseDismissedFlag {
  private readonly document = inject(DOCUMENT);

  /** True when the user opted out via the "don't show again" checkbox — the auto-open is skipped. */
  isDismissed(): boolean {
    return this.document.defaultView?.localStorage.getItem(STORAGE_KEY) === '1';
  }

  /** Persists the opt-out — the checkbox was ticked at close. */
  dismiss(): void {
    this.document.defaultView?.localStorage.setItem(STORAGE_KEY, '1');
  }

  /** Clears the opt-out — the checkbox was unticked at close, so auto-open resumes on the next visit. */
  restore(): void {
    this.document.defaultView?.localStorage.removeItem(STORAGE_KEY);
  }
}
