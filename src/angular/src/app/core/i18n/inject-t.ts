import { inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { TranslocoService } from '@jsverse/transloco';

/**
 * Translate function signature returned by `injectT()`.
 *
 * Exported so pure helper functions can accept `t` as a parameter:
 *   export function getMenuItems(session, t: TranslateFn): NavMenuItem[]
 */
export type TranslateFn = (key: string, params?: Record<string, unknown>) => string;

/**
 * Injects a reactive `t()` translation function.
 *
 * Reads a lang signal internally — Angular's reactive context tracks it during
 * template evaluation, so the component re-renders automatically when the
 * language changes (no wrapper div, no pipe, no extra imports needed).
 *
 * Usage in components:
 *   protected readonly t = injectT();
 *
 * Template:
 *   {{ t('products.title') }}
 *   [label]="t('common.save')"
 *
 * TypeScript:
 *   this.t('products.createSuccess')
 *
 * In services / stores (injection context required):
 *   readonly #t = injectT();
 *
 * In pure functions (pass `t` as parameter):
 *   export function getMenuItems(session, t: TranslateFn): NavMenuItem[]
 *
 * Signal reactivity explained:
 *   When the template calls t('key'), lang() is executed internally.
 *   Angular's reactive context registers lang as a dependency of the current view.
 *   When the language changes → lang signal emits → view is marked dirty → re-renders.
 */
export function injectT(): TranslateFn {
  const transloco = inject(TranslocoService);

  // toSignal converts langChanges$ Observable to a Signal<string>.
  // This must be called in an injection context (constructor / field initializer).
  const lang = toSignal(transloco.langChanges$, {
    initialValue: transloco.getActiveLang(),
  });

  return (key: string, params?: Record<string, unknown>): string => {
    // Reading lang() here establishes a signal dependency.
    // Angular tracks this during template evaluation and re-renders when lang changes.
    // The returned string value is intentionally discarded — only the "read" matters.
    lang();
    return transloco.translate(key, params);
  };
}
