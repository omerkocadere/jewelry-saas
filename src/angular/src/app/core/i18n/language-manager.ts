import { DOCUMENT } from '@angular/common';
import { computed, inject, signal, Service } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';
import { TranslocoService } from '@jsverse/transloco';
import type { Locale } from 'date-fns';
import { de, enUS, tr } from 'date-fns/locale';
import { PrimeNG } from 'primeng/config';
import { firstValueFrom } from 'rxjs';
import { getPrimeNGTranslation } from './primeng-locale';

/** BCP 47 locale tag — serves as both the UI language identifier and Angular locale. */
export type SupportedLang = 'tr-TR' | 'en-US' | 'de-DE';

/** Where an unrecognised tag lands, and what Transloco takes as its default and fallback. */
export const DEFAULT_LANG: SupportedLang = 'en-US';

interface LanguageOption {
  readonly label: string;
  readonly value: SupportedLang;
  /** Names the asset under `assets/flags/`. */
  readonly flagCode: string;
}

/**
 * The supported languages, in picker display order — and the only list of them. The picker rows,
 * `normalize()` and Transloco's `availableLangs` all read it, so a fourth language is one row here
 * plus the two `Record<SupportedLang, …>` tables the compiler then forces you to fill.
 *
 * Labels stay in their own language and are never translated: a reader looking for "Deutsch" cannot
 * find it under "Almanca".
 */
// Not `readonly LanguageOption[]`: PrimeNG types `options` as `any[]`, and TypeScript refuses a
// readonly array there. The fields are readonly, so the rows themselves still cannot be edited.
export const LANGUAGE_OPTIONS: LanguageOption[] = [
  { label: 'Türkçe', value: 'tr-TR', flagCode: 'tr' },
  { label: 'English', value: 'en-US', flagCode: 'us' },
  { label: 'Deutsch', value: 'de-DE', flagCode: 'de' },
];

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
  // The DOCUMENT token rather than the global `document`, to stay SSR-safe.
  private readonly document = inject(DOCUMENT);
  private readonly primeNG = inject(PrimeNG);
  // Declared before `currentLang`: field initializers run top-down, and getInitialLang() reads it.
  private readonly storage = injectLocalStorage();

  /**
   * The active locale tag. Constant for the page's lifetime — setLanguage() reloads rather than
   * writing it — but a signal because LOCALE_ID, the pipes and the picker all read it as one.
   */
  readonly currentLang = signal<SupportedLang>(this.getInitialLang()).asReadonly();

  readonly currentDateFnsLocale = computed<Locale>(() => DATE_FNS_LOCALES[this.currentLang()]);

  /**
   * Loads the initial translation file, then applies the locale everywhere that caches it.
   * Awaited by provideAppInitializer, so none of it races the first render.
   */
  async init(): Promise<void> {
    const lang = this.currentLang();
    // `defaultValue` because an empty completion must not abort bootstrap: bare `firstValueFrom`
    // rejects with EmptyError and Angular turns that into a blank page. `lastValueFrom` is not the
    // way out — it throws the same error on the same input.
    await firstValueFrom(this.transloco.load(lang), { defaultValue: undefined });
    this.transloco.setActiveLang(lang);
    this.primeNG.setTranslation(getPrimeNGTranslation(lang));
    this.document.documentElement.lang = lang.slice(0, 2);
  }

  /** Adopts the language stored on the backend profile. Reloads the page when it differs. */
  syncFromProfile(preferredLang: string | null | undefined): void {
    if (!preferredLang) return;
    const lang = this.normalize(preferredLang);
    if (lang !== this.currentLang()) {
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

  private getInitialLang(): SupportedLang {
    const stored = this.storage.get(LANG_STORAGE_KEY);
    if (stored) return this.normalize(stored);

    // The `?.` belongs on defaultView, not on `.language`: TypeScript's DOM lib types
    // navigator.language as `string`, so it is the window that may be missing, never the tag.
    return this.normalize(this.document.defaultView?.navigator.language);
  }

  /** Maps any language tag (short or BCP 47, backend or browser) to a SupportedLang. */
  private normalize(raw: string | null | undefined): SupportedLang {
    const code = raw?.slice(0, 2).toLowerCase();
    return LANGUAGE_OPTIONS.find((o) => o.value.slice(0, 2) === code)?.value ?? DEFAULT_LANG;
  }
}
