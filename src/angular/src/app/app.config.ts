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
import {
  languageInterceptor,
  LanguageService,
  TranslocoHttpLoader,
  TranslocoTitleStrategy,
} from './core/i18n';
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

// Custom premium preset with Muted Gold / Champagne as primary color (Luxury jewelry theme)
const KuyumPreset = definePreset(Aura, {
  primitive: {
    // Info: Slate/Teal-ish blue instead of pure neon blue
    blue: {
      50: '#f4f6f8',
      100: '#e4e8ec',
      200: '#cbd4dc',
      300: '#a7b6c5',
      400: '#7c94a8',
      500: '#5e7a90',
      600: '#4a6276',
      700: '#3d4f61',
      800: '#354351',
      900: '#2f3944',
      950: '#1e252c',
    },
    // Success: Soft Sage/Olive green instead of toxic neon green
    green: {
      50: '#f5f7f5',
      100: '#e5ebe5',
      200: '#ccd8cc',
      300: '#aabda9',
      400: '#84a083',
      500: '#678666',
      600: '#506b4f',
      700: '#415540',
      800: '#364635',
      900: '#2d3b2c',
      950: '#172117',
    },
    // Warn: Ochre/Bronze instead of harsh yellow (complements our Champagne primary)
    orange: {
      50: '#fcf9f2',
      100: '#f7f0e1',
      200: '#efdfc0',
      300: '#dfbc89',
      400: '#d09e5b',
      500: '#c28131',
      600: '#ab6326',
      700: '#8f4a23',
      800: '#733b21',
      900: '#5f321e',
      950: '#36180d',
    },
    // Danger/Error: Muted Rose/Burgundy instead of screaming traffic-light red
    red: {
      50: '#fdf4f4',
      100: '#fce6e6',
      200: '#fad1d1',
      300: '#f5b0b0',
      400: '#eb8686',
      500: '#dd6262',
      600: '#c84343',
      700: '#a83333',
      800: '#8b2d2d',
      900: '#752b2b',
      950: '#3f1111',
    },
  },
  semantic: {
    primary: {
      50: '#faf9f8',
      100: '#f3f0ea',
      200: '#e5ddd3',
      300: '#d3c4b3',
      400: '#bfa38b',
      500: '#af8c6d',
      600: '#9d765b',
      700: '#83604b',
      800: '#6c5141',
      900: '#594438',
      950: '#32251e',
    },
    colorScheme: {
      light: {
        surface: {
          0: '#ffffff',
          50: '#faf9f8',
          100: '#f4f3f1',
          200: '#e8e6e1',
          300: '#dcd9d1',
          400: '#cecac1',
          500: '#bfbab0',
          600: '#a39f96',
          700: '#87837b',
          800: '#6b6861',
          900: '#4f4d48',
          950: '#2a2826',
        },
      },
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
