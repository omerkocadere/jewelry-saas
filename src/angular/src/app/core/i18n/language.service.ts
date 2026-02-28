import { DOCUMENT } from '@angular/common';
import { computed, inject, Injectable, signal } from '@angular/core';
import { TranslocoService } from '@jsverse/transloco';
import { Observable, tap } from 'rxjs';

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
  readonly #document = inject(DOCUMENT);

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
  init(): Observable<unknown> {
    const lang = this.#currentLang();
    return this.transloco.load(lang).pipe(
      tap(() => {
        this.transloco.setActiveLang(lang);
        // Set the <html lang="..."> attribute for accessibility and SEO.
        this.#document.documentElement.lang = lang;
      }),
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

  /** Switch the active language and persist the choice. */
  setLanguage(lang: SupportedLang): void {
    this.#currentLang.set(lang);
    localStorage.setItem(LANG_STORAGE_KEY, lang);
    this.transloco.setActiveLang(lang);
    this.#document.documentElement.lang = lang;
  }

  private getInitialLang(): SupportedLang {
    const stored = localStorage.getItem(LANG_STORAGE_KEY);
    if (stored) return this.normalize(stored);

    // navigator.language is typed as `string` in TypeScript's DOM lib — never undefined.
    // Removing ?. keeps the inferred type as `string` and avoids widening to `string | undefined`.
    const browser = navigator.language.slice(0, 2).toLowerCase();
    return this.normalize(browser);
  }

  private normalize(raw: string | null | undefined): SupportedLang {
    if (raw === 'tr') return 'tr';
    if (raw === 'de') return 'de';
    return 'en';
  }
}
