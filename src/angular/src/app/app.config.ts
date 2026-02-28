import { registerLocaleData } from '@angular/common';
import {
  provideHttpClient,
  withFetch,
  withInterceptors,
  withNoXsrfProtection,
} from '@angular/common/http';
import localeDe from '@angular/common/locales/de';
import localeEn from '@angular/common/locales/en';
import localeTr from '@angular/common/locales/tr';
import {
  ApplicationConfig,
  inject,
  isDevMode,
  LOCALE_ID,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import {
  provideRouter,
  TitleStrategy,
  withComponentInputBinding,
  withRouterConfig,
  withViewTransitions,
} from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';
import { provideEnvironmentNgxMask } from 'ngx-mask';
import { ConfirmationService, MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { environment } from '../environments/environment';
import { routes } from './app.routes';
import { API_BASE_URL } from './core/api/api-client';
import { authInterceptor } from './core/auth/auth.interceptor';
import { AuthService } from './core/auth/auth.service';
import { languageInterceptor, LanguageService, TranslocoHttpLoader, TranslocoTitleStrategy } from './core/i18n';
import { credentialsInterceptor } from './core/interceptors/credentials.interceptor';
import { errorInterceptor } from './core/interceptors/error/error.interceptor';
import { loadingInterceptor } from './core/interceptors/loading.interceptor';
import { subscriptionStatusInterceptor } from './core/interceptors/subscription-status.interceptor';

// Register locale data for all supported languages.
// Required for DatePipe, CurrencyPipe, DecimalPipe, PercentPipe to format
// numbers and dates correctly per locale (e.g. 1.234,56 vs 1,234.56).
registerLocaleData(localeTr, 'tr-TR');
registerLocaleData(localeEn, 'en-US');
registerLocaleData(localeDe, 'de-DE');

// Custom preset with amber/yellow as primary color (jewelry theme)
const KuyumPreset = definePreset(Aura, {
  semantic: {
    primary: {
      50: '{amber.50}',
      100: '{amber.100}',
      200: '{amber.200}',
      300: '{amber.300}',
      400: '{amber.400}',
      500: '{amber.500}',
      600: '{amber.600}',
      700: '{amber.700}',
      800: '{amber.800}',
      900: '{amber.900}',
      950: '{amber.950}',
    },
  },
});

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(),
      withRouterConfig({
        paramsInheritanceStrategy: 'always',
      }),
      withViewTransitions(),
    ),
    // Route title translation: route titles are translation keys (e.g. 'home'),
    // TranslocoTitleStrategy resolves them via 'routes.home' → 'Home | KuyumSmart'
    { provide: TitleStrategy, useClass: TranslocoTitleStrategy },
    provideHttpClient(
      withFetch(), // Fetch API (Angular 18+) — uses native fetch instead of XHR, compatible with zoneless
      withInterceptors([
        credentialsInterceptor, // 1. withCredentials: true (cookie transmission)
        languageInterceptor, // 2. Accept-Language header (language info)
        authInterceptor, // 3. 401 → logout (skipped during init)
        loadingInterceptor, // 4. Loading spinner
        subscriptionStatusInterceptor, // 5. Subscription check
        errorInterceptor, // 6. Error handling
      ]),
      withNoXsrfProtection(), // XSRF disabled: SameSite=Lax + JSON-only = sufficient CSRF protection
    ),
    providePrimeNG({
      theme: {
        preset: KuyumPreset,
        options: {
          darkModeSelector: 'none',
          cssLayer: {
            name: 'primeng',
            order: 'theme, base, primeng',
          },
        },
      },
    }),
    provideEnvironmentNgxMask(),
    // LOCALE_ID: resolved once at bootstrap from LanguageService.currentLocale().
    // LanguageService reads its initial language from localStorage (or browser preference)
    // BEFORE this factory runs — so the correct locale is always provided at startup.
    // When the user switches languages, setLanguage() saves to localStorage and triggers
    // a full page reload, ensuring LOCALE_ID (and therefore all Angular date/currency/number
    // pipes) are always in sync with Transloco and PrimeNG.
    {
      provide: LOCALE_ID,
      useFactory: () => inject(LanguageService).currentLocale(),
    },

    // i18n — Transloco
    provideTransloco({
      config: {
        availableLangs: ['tr', 'en', 'de'],
        defaultLang: 'en',
        fallbackLang: 'en',
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
        missingHandler: {
          useFallbackTranslation: true,
        },
      },
      loader: TranslocoHttpLoader,
    }),
    // API Base URL (clients are providedIn: 'root' via NSwag useSingletonProvider)
    { provide: API_BASE_URL, useValue: environment.apiUrl },

    // App Initialization (runs before app renders, in order of declaration)

    // 1. Load translations first — prevents flash of untranslated content (FOUC).
    provideAppInitializer(() => inject(LanguageService).init()),

    // 2. Restore auth session.
    provideAppInitializer(() => {
      const authService = inject(AuthService);

      // Return Observable directly — provideAppInitializer subscribes and waits for completion.
      // Only restore auth session - lookup data will be loaded reactively via effect()
      return authService.initialize();
    }),

    // PrimeNG Services
    MessageService,
    ConfirmationService,
  ],
};
