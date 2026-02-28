import { DOCUMENT } from '@angular/common';
import { computed, inject, Injectable, signal } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { PrimeNG } from 'primeng/config';
import { map, Observable, tap } from 'rxjs';
import { getPrimeNGTranslation } from './primeng-locale';

export type SupportedLang = 'tr' | 'en' | 'de';

const LANG_STORAGE_KEY = 'ks_lang';

const LOCALE_MAP: Record<SupportedLang, string> = {
  tr: 'tr-TR',
  en: 'en-US',
  de: 'de-DE',
};

/**
 * Manages the active UI language.
 *
 * init() must be called via provideAppInitializer() so Angular waits for
 * the translation file to load before the first render, preventing FOUC.
 */
@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly transloco = inject(TranslocoService);
  // Use the DOCUMENT token instead of the global `document` to stay SSR-safe.
  private readonly document = inject(DOCUMENT);
  private readonly primeNG = inject(PrimeNG);

  readonly #currentLang = signal<SupportedLang>(this.getInitialLang());

  /** Active language as a readonly signal. */
  readonly currentLang = this.#currentLang.asReadonly();

  /**
   * BCP 47 locale tag derived from the active language, e.g. 'tr-TR'.
   * Declared as computed() so it participates in Angular's signal graph:
   * memoized, lazy, and composable with other signal APIs.
   */
  readonly currentLocale = computed(() => LOCALE_MAP[this.#currentLang()]);

  /**
   * Load translations for the initial language.
   * Return value is an Observable so Angular APP_INITIALIZER can await it,
   * guaranteeing translations are available before the first render.
   */
  init(): Observable<void> {
    const lang = this.#currentLang();
    return this.transloco.load(lang).pipe(
      // Apply all locale side-effects after the translation file has loaded.
      tap(() => this.applyLang(lang)),
      // Project to void: the caller (provideAppInitializer) only needs completion, not the value.
      map(() => void 0),
    );
  }

  /**
   * Called after a successful profile fetch to sync the language
   * preference stored in the backend.
   */
  syncFromProfile(preferredLang: string | null | undefined): void {
    if (!preferredLang) return;
    const lang = this.normalize(preferredLang);
    if (lang !== this.#currentLang()) {
      this.setLanguage(lang);
    }
  }

  /** Switch the active language, persist the choice, and reload so Angular's
   * LOCALE_ID (date/currency/number pipes) is re-evaluated at bootstrap.
   *
   * Transloco + PrimeNG would update immediately without reload, but Angular's
   * built-in pipes are bound to the LOCALE_ID token which is resolved ONCE at
   * startup. A full-page reload is the simplest and most reliable way to ensure
   * all three layers (Transloco, PrimeNG, Angular pipes) are in sync.
   */
  setLanguage(lang: SupportedLang): void {
    // Persist BEFORE reload so getInitialLang() picks up the new value on next bootstrap.
    this.document.defaultView?.localStorage.setItem(LANG_STORAGE_KEY, lang);
    this.document.defaultView?.location.reload();
  }

  /**
   * Applies all locale-related side effects for the given language.
   * Called from both init() (on first load) and setLanguage() (on user switch).
   *
   * - Tells Transloco which language is active → injectT() re-renders.
   * - Updates PrimeNG components (DatePicker, Paginator, etc.).
   * - Updates <html lang="..."> for accessibility and SEO.
   */
  private applyLang(lang: SupportedLang): void {
    this.transloco.setActiveLang(lang);
    this.primeNG.setTranslation(getPrimeNGTranslation(lang));
    this.document.documentElement.lang = lang;
  }

  private getInitialLang(): SupportedLang {
    // Use document.defaultView instead of global `localStorage`/`navigator` to stay platform-safe.
    const win = this.document.defaultView;
    const stored = win?.localStorage.getItem(LANG_STORAGE_KEY);
    if (stored) return this.normalize(stored);

    // navigator.language is typed as `string` in TypeScript's DOM lib — never undefined.
    // `win?.navigator.language` keeps optional chaining at the window level, not on .language.
    const browser = win?.navigator.language.slice(0, 2).toLowerCase();
    return this.normalize(browser);
  }

  private normalize(raw: string | null | undefined): SupportedLang {
    if (raw === 'tr') return 'tr';
    if (raw === 'de') return 'de';
    return 'en';
  }
}
