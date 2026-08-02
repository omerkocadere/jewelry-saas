import { DOCUMENT, inject } from '@angular/core';

/** Read/write access to `localStorage` that cannot throw and cannot assume a browser. */
export interface SafeLocalStorage {
  get(key: string): string | null;
  set(key: string, value: string): void;
  remove(key: string): void;
}

/**
 * `localStorage`, made safe to call from anywhere.
 *
 * Five places had grown their own `document.defaultView?.localStorage` dance — the layout's compact
 * mode, the theme preference, the language choice, the AI Studio showcase opt-out and the product
 * list's column selection — and one of them (`showcase-dismissed-flag`) says outright that it is
 * "mirroring LanguageManager's pattern". Only the product list wrapped it in try/catch, so the other
 * four would throw outright in the two cases where this API is not merely absent but hostile:
 *
 * - Reading `window.localStorage` raises `SecurityError` when the browser blocks site data (Safari's
 *   "Block All Cookies", Chrome's third-party-context restrictions). The optional chaining on
 *   `defaultView` does not help — the property access itself is what throws.
 * - `setItem` raises `QuotaExceededError` when the origin's quota is full, and in Safari Private
 *   Browsing on older versions where the quota is zero.
 *
 * A preference failing to persist is never worth breaking the page over, so every operation degrades
 * to a no-op (or `null`) instead.
 *
 * Deliberately *not* a `persistedSignal(key, fallback)`: the five callers store a boolean, an enum
 * whose default means "remove the key", a language code, a flag and a JSON array — and two of them
 * need extra work inside their setter. One codec-shaped signature covering all of that would be more
 * machinery than the duplication it removes. The storage access is the part that was genuinely the
 * same, so that is the part that moved.
 *
 * Must be called from an injection context.
 */
export function injectLocalStorage(): SafeLocalStorage {
  // Reached through the document rather than a global so this also holds outside a browser.
  const document = inject(DOCUMENT);

  /**
   * One guard for all three operations: the `localStorage` property access, the call, or both can
   * throw, and every caller wants the same answer — the preference is lost, the app is not.
   */
  const attempt = <T>(op: (storage: Storage) => T, fallback: T): T => {
    try {
      const storage = document.defaultView?.localStorage;
      return storage ? op(storage) : fallback;
    } catch {
      return fallback;
    }
  };

  return {
    get: (key) => attempt((s) => s.getItem(key), null),
    set: (key, value) => attempt((s) => s.setItem(key, value), undefined),
    remove: (key) => attempt((s) => s.removeItem(key), undefined),
  };
}
