import { DOCUMENT, IMAGE_LOADER, ImageLoaderConfig, registerLocaleData } from '@angular/common';
import { provideHttpClient, withInterceptors, withNoXsrfProtection, withXhr } from '@angular/common/http';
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
  PreloadAllModules,
  provideRouter,
  TitleStrategy,
  withComponentInputBinding,
  withPreloading,
  withRouterConfig,
  withViewTransitions,
} from '@angular/router';
import { ThemeManager } from '@core/ui';
import { provideTransloco } from '@jsverse/transloco';
import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';
import { provideEnvironmentNgxMask } from 'ngx-mask';
import { ConfirmationService, MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { environment } from '../environments/environment';
import { routes } from './app.routes';
import { API_BASE_URL } from './core/api/api-client';
import { AuthManager } from './core/auth/auth-manager';
import { authInterceptor } from './core/auth/auth.interceptor';
import {
  languageInterceptor,
  LanguageManager,
  TranslocoHttpLoader,
  TranslocoTitleStrategy,
} from './core/i18n';
import { credentialsInterceptor } from './core/interceptors/credentials.interceptor';
import { errorInterceptor } from './core/interceptors/error/error.interceptor';
import { loadingInterceptor } from './core/interceptors/loading.interceptor';
import { subscriptionStatusInterceptor } from './core/interceptors/subscription-status.interceptor';
import { provideTouchRipple } from './core/utils/touch-ripple.provider';

// Register locale data for all supported languages.
// Required for DatePipe, CurrencyPipe, DecimalPipe, PercentPipe to format
// numbers and dates correctly per locale (e.g. 1.234,56 vs 1,234.56).
registerLocaleData(localeTr, 'tr-TR');
registerLocaleData(localeEn, 'en-US');
registerLocaleData(localeDe, 'de-DE');

// Custom premium preset with Muted Gold / Champagne as primary color (Luxury jewelry theme)
const KuyumPreset = definePreset(Aura, {
  primitive: {
    // Info: Medium Blue — clear and professional
    blue: {
      50: '#eff5fb',
      100: '#d9e8f5',
      200: '#b3d1eb',
      300: '#7fb3db',
      400: '#5094c9',
      500: '#3a7ab8',
      600: '#2d619a',
      700: '#264e7d',
      800: '#214065',
      900: '#1e3554',
      950: '#111e33',
    },
    // Success: Forest Green — natural and readable
    green: {
      50: '#edf7f2',
      100: '#d2ede2',
      200: '#a5dbc5',
      300: '#6cc4a3',
      400: '#37a880',
      500: '#1d8f68',
      600: '#177554',
      700: '#155e43',
      800: '#124c37',
      900: '#103f2e',
      950: '#07241a',
    },
    // Warn: Amber — warm, readable, easy on the eye
    orange: {
      50: '#fdf7ed',
      100: '#faedcf',
      200: '#f5d89f',
      300: '#ecbb64',
      400: '#e29d33',
      500: '#cc8518',
      600: '#ad6c14',
      700: '#8b5315',
      800: '#724317',
      900: '#5e3717',
      950: '#351d0a',
    },
    // Danger/Error: Muted Ruby — clear danger without screaming
    red: {
      50: '#fef3f3',
      100: '#fde4e4',
      200: '#fac8c8',
      300: '#f59e9e',
      400: '#ec6a6a',
      500: '#d94848',
      600: '#be3232',
      700: '#9d2828',
      800: '#822121',
      900: '#6c1f1f',
      950: '#3d0e0e',
    },
  },
  semantic: {
    // Monotonic gold scale anchored on brand color #F2B749 (H38°, S86%, L61%).
    // 50–400: tints, selections, highlights. 500: primary actions. 600–950: hover, pressed, accents.
    primary: {
      50: '#fffbf2',
      100: '#fef2d6',
      200: '#fde1a3',
      300: '#faca6a',
      400: '#f7bd50',
      500: '#F2B749', // Brand Gold ✦
      600: '#d9961e',
      700: '#b87710',
      800: '#8c590a',
      900: '#5e3a06',
      950: '#301d03',
    },
    colorScheme: {
      light: {
        primary: {
          contrastColor: '{primary.900}', // gold bg needs dark label (#F2B749 vs white = 1.80:1; vs 900 = 5.3:1)
        },
      },
      dark: {
        primary: {
          contrastColor: '{primary.900}',
        },
      },
    },
  },
  components: {
    button: {
      colorScheme: {
        light: {
          root: {
            secondary: {
              background: '{surface.200}',
              hoverBackground: '{surface.300}',
              activeBackground: '{surface.300}',
              borderColor: '{surface.300}',
              hoverBorderColor: '{surface.400}',
              activeBorderColor: '{surface.400}',
              color: '{surface.700}',
              hoverColor: '{surface.800}',
              activeColor: '{surface.800}',
            },
          },
          outlined: {
            secondary: {
              hoverBackground: '{surface.100}',
              activeBackground: '{surface.200}',
              borderColor: '{surface.400}',
              color: '{surface.600}',
            },
          },
          text: {
            secondary: {
              hoverBackground: '{surface.200}',
              activeBackground: '{surface.200}',
              color: '{surface.600}',
            },
          },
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
      withPreloading(PreloadAllModules),
      withViewTransitions(),
    ),
    // Route title translation: route titles are translation keys (e.g. 'home'),
    // TranslocoTitleStrategy resolves them via 'routes.home' → 'Home | KuyumSmart'
    { provide: TitleStrategy, useClass: TranslocoTitleStrategy },
    provideHttpClient(
      // NOTE: withXhr() required — Angular v22 switched the default HttpClient backend to FetchBackend.
      // FetchBackend does not support HttpEventType.UploadProgress. Product image uploads
      // rely on upload progress tracking, so XHR backend must be explicitly opted in.
      withXhr(),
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
      ripple: true,
      theme: {
        preset: KuyumPreset,
        options: {
          // PrimeNG dark mode is intentionally disabled globally.
          // Dark mode is scoped to the product-detail page only via Tailwind's
          // @custom-variant dark — the `.dark` class on <html> drives Tailwind dark: variants
          // but PrimeNG's token system does not respond to it.
          darkModeSelector: 'none',
          cssLayer: {
            name: 'primeng',
            order: 'theme, base, primeng',
          },
        },
      },
    }),
    provideEnvironmentNgxMask(),
    // LOCALE_ID is resolved once at bootstrap from LanguageManager.currentLang().
    // setLanguage() triggers a page reload so LOCALE_ID picks up the new locale
    // on the next bootstrap (Angular built-in pipes: CurrencyPipe, DatePipe, etc.).
    { provide: LOCALE_ID, useFactory: () => inject(LanguageManager).currentLang() },

    // i18n — Transloco
    provideTransloco({
      config: {
        availableLangs: ['tr-TR', 'en-US', 'de-DE'],
        defaultLang: 'en-US',
        fallbackLang: 'en-US',
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
        missingHandler: {
          useFallbackTranslation: false,
        },
      },
      loader: TranslocoHttpLoader,
    }),
    // API Base URL (clients are providedIn: 'root' via NSwag useSingletonProvider)
    { provide: API_BASE_URL, useValue: environment.apiUrl },

    // Pass-through loader: the backend already returns the exact signed CloudFront URL to display, and
    // the CDN has no on-the-fly width resizing — so NgOptimizedImage must not rewrite the URL. Images
    // opt out of srcset generation via `disableOptimizedSrcset`; we pick the right variant server-side.
    { provide: IMAGE_LOADER, useValue: (config: ImageLoaderConfig) => config.src },

    // App Initialization (runs before app renders, in order of declaration)

    // 0. Warm the image-CDN connection (DNS + TLS) before the first image fetch. The link also
    //    satisfies NgOptimizedImage's preconnect check, so no dev warning for priority images.
    provideAppInitializer(() => {
      const cdnUrl = environment.cdnUrl;
      if (!cdnUrl) return;
      const doc = inject(DOCUMENT);
      const link = doc.createElement('link');
      link.rel = 'preconnect';
      link.href = cdnUrl;
      link.crossOrigin = 'anonymous'; // signed-URL image requests are CORS-mode
      doc.head.appendChild(link);
    }),

    // 1. Load translations first — prevents flash of untranslated content (FOUC).
    provideAppInitializer(() => inject(LanguageManager).init()),

    // 2. Apply stored theme preference before any render to avoid flash.
    provideAppInitializer(() => {
      inject(ThemeManager); // Constructor applies class synchronously.
    }),

    // 3. Restore auth session.
    provideAppInitializer(() => {
      const authService = inject(AuthManager);

      // Return Observable directly — provideAppInitializer subscribes and waits for completion.
      // Only restore auth session - lookup data will be loaded reactively via effect()
      return authService.initialize();
    }),

    // PrimeNG Services
    MessageService,
    ConfirmationService,

    // Fix PrimeNG Ripple on touch devices (global, zero-template-change solution)
    provideTouchRipple(),
  ],
};
