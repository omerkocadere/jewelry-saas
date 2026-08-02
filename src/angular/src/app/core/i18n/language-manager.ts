import { DOCUMENT } from '@angular/common';
import { computed, inject, signal, Service } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';
import { TranslocoService } from '@jsverse/transloco';
import type { Locale } from 'date-fns';
import { de, enUS, tr } from 'date-fns/locale';
import { PrimeNG } from 'primeng/config';
import { map, Observable, tap } from 'rxjs';
import { getPrimeNGTranslation } from './primeng-locale';

/** BCP 47 locale tag — serves as both the UI language identifier and Angular locale. */
export type SupportedLang = 'tr-TR' | 'en-US' | 'de-DE';

const DATE_FNS_LOCALES: Record<SupportedLang, Locale> = {
  'tr-TR': tr,
  'en-US': enUS,
  'de-DE': de,
};

const LANG_STORAGE_KEY = 'ks_lang';

/**
 * Manages the active UI language.
 *
 * init() must be called via provideAppInitializer() so Angular waits for
 * the translation file to load before the first render, preventing FOUC.
 */
@Service()
export class LanguageManager {
  private readonly transloco = inject(TranslocoService);
  // Use the DOCUMENT token instead of the global `document` to stay SSR-safe.
  private readonly document = inject(DOCUMENT);
  private readonly primeNG = inject(PrimeNG);
  // Declared before `#currentLang`: field initializers run top-down, and getInitialLang() reads it.
  private readonly storage = injectLocalStorage();

  readonly #currentLang = signal<SupportedLang>(this.getInitialLang());

  /**
   * Active BCP 47 locale tag as a readonly signal, e.g. 'tr-TR'.
   * Used directly for LOCALE_ID, Transloco, PrimeNG, and Accept-Language header.
   */
  readonly currentLang = this.#currentLang.asReadonly();

  /** date-fns Locale object derived from the active language. */
  readonly currentDateFnsLocale = computed<Locale>(() => DATE_FNS_LOCALES[this.#currentLang()]);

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

  /**
   * Switch the active language, persist the choice, and reload the page.
   *
   * Reload is required so LOCALE_ID (resolved once at bootstrap) picks up
   * the new locale for Angular's built-in pipes (CurrencyPipe, DatePipe, etc.).
   */
  setLanguage(lang: SupportedLang): void {
    this.storage.set(LANG_STORAGE_KEY, lang);
    this.document.defaultView?.location.reload();
  }

  /**
   * Applies all locale-related side effects for the given language.
   * Called from init() on first load — setLanguage() triggers a reload instead.
   *
   * - Tells Transloco which language is active → injectT() re-renders.
   * - Updates PrimeNG components (DatePicker, Paginator, etc.).
   * - Updates <html lang="..."> for accessibility and SEO.
   */
  private applyLang(lang: SupportedLang): void {
    this.transloco.setActiveLang(lang);
    this.primeNG.setTranslation(getPrimeNGTranslation(lang));
    this.document.documentElement.lang = lang.slice(0, 2);
  }

  private getInitialLang(): SupportedLang {
    const stored = this.storage.get(LANG_STORAGE_KEY);
    if (stored) return this.normalize(stored);

    // Use document.defaultView instead of the global `navigator` to stay platform-safe.
    // navigator.language is typed as `string` in TypeScript's DOM lib — never undefined, so the
    // optional chaining belongs at the window level, not on `.language`.
    const browser = this.document.defaultView?.navigator.language;
    return this.normalize(browser);
  }

  /** Maps any language tag (short or BCP47, backend or browser) to a SupportedLang. */
  private normalize(raw: string | null | undefined): SupportedLang {
    if (!raw) return 'en-US';
    const code = raw.slice(0, 2).toLowerCase();
    if (code === 'tr') return 'tr-TR';
    if (code === 'de') return 'de-DE';
    return 'en-US';
  }
}
