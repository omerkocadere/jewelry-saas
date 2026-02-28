import { registerLocaleData } from '@angular/common';
import {
  provideHttpClient,
  withFetch,
  withInterceptors,
  withNoXsrfProtection,
} from '@angular/common/http';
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
import { LanguageService, TranslocoHttpLoader } from './core/i18n';
import { credentialsInterceptor } from './core/interceptors/credentials.interceptor';
import { errorInterceptor } from './core/interceptors/error/error.interceptor';
import { loadingInterceptor } from './core/interceptors/loading.interceptor';
import { subscriptionStatusInterceptor } from './core/interceptors/subscription-status.interceptor';

// Register Turkish locale for date/number/currency formatting
// Turkish format: 1.234,56 TL (dot = thousands, comma = decimal)
registerLocaleData(localeTr, 'tr-TR');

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
    provideHttpClient(
      withFetch(), // Fetch API (Angular 18+) — XHR yerine native fetch, zoneless uyumlu
      withInterceptors([
        credentialsInterceptor, // 1. withCredentials: true (cookie gönderimi)
        authInterceptor, // 2. 401 → logout (init sırasında skip)
        loadingInterceptor, // 3. Loading spinner
        subscriptionStatusInterceptor, // 4. Subscription kontrolü
        errorInterceptor, // 5. Error handling
      ]),
      withNoXsrfProtection(), // XSRF disabled: SameSite=Lax + JSON-only = yeterli CSRF koruması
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
    // ⚠️ LOCALE_ID: static 'tr-TR' for now. Phase 7 will replace this with
    // a dynamic locale derived from LanguageService.currentLocale.
    { provide: LOCALE_ID, useValue: 'tr-TR' },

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
