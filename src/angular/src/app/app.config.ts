import { IMAGE_LOADER, ImageLoaderConfig, registerLocaleData } from '@angular/common';
import {
  provideHttpClient,
  withInterceptors,
  withNoXsrfProtection,
  withXhr,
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
  PreloadAllModules,
  provideRouter,
  TitleStrategy,
  withComponentInputBinding,
  withPreloading,
  withRouterConfig,
  withViewTransitions,
} from '@angular/router';
import { API_BASE_URL } from '@core/api/api-client';
import { AuthManager } from '@core/auth';
import {
  languageInterceptor,
  LanguageManager,
  TranslocoHttpLoader,
  TranslocoTitleStrategy,
} from '@core/i18n';
import {
  authInterceptor,
  credentialsInterceptor,
  errorInterceptor,
  loadingInterceptor,
  subscriptionStatusInterceptor,
} from '@core/interceptors';
import { NotificationManager } from '@core/services/notification-manager';
import { KuyumPreset, ThemeManager } from '@core/theme';
import { provideCdnPreconnect } from '@core/utils/cdn-preconnect.provider';
import { provideNavigationReset } from '@core/utils/navigation-reset.provider';
import { environment } from '@environments/environment';
import { provideTransloco } from '@jsverse/transloco';
import { provideEnvironmentNgxMask } from 'ngx-mask';
import { MessageService } from 'primeng/api';
import { providePrimeNG } from 'primeng/config';
import { routes } from './app.routes';

// Register locale data for all supported languages.
// Required for DatePipe, CurrencyPipe, DecimalPipe, PercentPipe to format
// numbers and dates correctly per locale (e.g. 1.234,56 vs 1,234.56).
registerLocaleData(localeTr, 'tr-TR');
registerLocaleData(localeEn, 'en-US');
registerLocaleData(localeDe, 'de-DE');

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
      license: environment.primeUiLicenseKey,
      // Overlays render at the document body by default, so individual components no longer repeat
      // `appendTo="body"`. Needed app-wide because dialogs and drawers create stacking contexts that
      // would otherwise clip any select/popover opened inside them.
      overlayAppendTo: 'body',
      theme: {
        preset: KuyumPreset,
        options: {
          // Matches the `.dark` class ThemeManager puts on <html> and Tailwind's @custom-variant.
          // This emits a single rule — `.dark { color-scheme: dark }` — because every theme token is
          // a native CSS `light-dark()` that reads `color-scheme`. One class flips PrimeNG tokens,
          // Tailwind `dark:` variants and native form controls together.
          darkModeSelector: '.dark',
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

    // 0. Warm the image-CDN connection before the first image fetch.
    provideCdnPreconnect(),

    // 1. Load translations first — prevents flash of untranslated content (FOUC).
    provideAppInitializer(() => inject(LanguageManager).init()),

    // 2. Apply stored theme preference before any render to avoid flash.
    provideAppInitializer(() => {
      inject(ThemeManager); // Constructor applies class synchronously.
    }),

    // 3. Restore the auth session. The returned Observable is awaited before the app renders;
    //    lookup data is not loaded here, it arrives reactively once the session lands.
    provideAppInitializer(() => inject(AuthManager).initialize()),

    // 4. Construct the notification manager so the SSE stream connects as soon as the user
    //    authenticates, independent of which layout mode (compact/normal) is mounted. It only
    //    subscribes to the session signal here — connecting happens reactively, nothing blocks.
    provideAppInitializer(() => {
      inject(NotificationManager);
    }),

    // 5. Clear page-scoped UI state (validation errors, global dialog) on every NavigationStart.
    provideNavigationReset(),

    // Required by p-toast, which ToastHelper drives. ConfirmationService is deliberately absent:
    // confirmations run through ConfirmDialogHelper and a plain p-dialog, not p-confirmdialog.
    MessageService,
  ],
};
