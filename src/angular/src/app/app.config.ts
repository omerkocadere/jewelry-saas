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
  provideRouter,
  TitleStrategy,
  withComponentInputBinding,
  withPreloading,
  withRouterConfig,
} from '@angular/router';
import { authInterceptor, AuthManager, PreloadWhenAuthenticated } from '@core/auth';
import {
  DEFAULT_LANG,
  LANGUAGE_OPTIONS,
  languageInterceptor,
  LanguageManager,
  TranslocoHttpLoader,
  TranslocoTitleStrategy,
} from '@core/i18n';
import {
  apiBaseUrlInterceptor,
  credentialsInterceptor,
  errorInterceptor,
  subscriptionStatusInterceptor,
  timeoutInterceptor,
} from '@core/interceptors';
import { NotificationManager } from '@core/services/notification-manager';
import { KuyumPreset, ThemeManager } from '@core/theme';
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
      withPreloading(PreloadWhenAuthenticated),
      // No `withViewTransitions()`. A View Transition paints the whole document into a snapshot and
      // shows *that* until the new view has rendered — so it does not overlap the navigation, it
      // hides it behind a frozen frame. Measured on a phone-sized viewport at 4x CPU throttle,
      // /home → /products sat frozen for 2.7s: 514ms to take the snapshot, then 2.0s of lazy chunk
      // and table render with nothing on screen moving. The cross-fade it buys is worth less than
      // the interactivity it costs, and it costs the most exactly where the device is slowest.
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
        apiBaseUrlInterceptor, // 1. `/api/...` → absolute URL in development
        credentialsInterceptor, // 2. withCredentials: true (cookie transmission)
        languageInterceptor, // 3. Accept-Language header (language info)
        authInterceptor, // 4. 401 → logout (skipped during init)
        subscriptionStatusInterceptor, // 5. Subscription check
        errorInterceptor, // 6. Error handling
        // 7. Innermost on purpose: a stalled request has to fail *inside* the error interceptor for
        // it to be reported like any other failure.
        timeoutInterceptor,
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
      // A dropdown's list keeps the wheel at its end: the browser would hand the rest of the scroll
      // to the page under it, and the list being read would stay put while the page slid away.
      pt: {
        select: { listContainer: { class: 'overscroll-contain' } },
        autoComplete: { listContainer: { class: 'overscroll-contain' } },
      },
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
        availableLangs: LANGUAGE_OPTIONS.map((o) => o.value),
        defaultLang: DEFAULT_LANG,
        fallbackLang: DEFAULT_LANG,
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
        missingHandler: {
          useFallbackTranslation: false,
        },
      },
      loader: TranslocoHttpLoader,
    }),
    // Pass-through loader: the backend already returns the exact signed CloudFront URL to display, and
    // the CDN has no on-the-fly width resizing — so NgOptimizedImage must not rewrite the URL. Images
    // opt out of srcset generation via `disableOptimizedSrcset`; we pick the right variant server-side.
    { provide: IMAGE_LOADER, useValue: (config: ImageLoaderConfig) => config.src },

    // App Initialization (runs before app renders, in order of declaration)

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

    // 5. Close the global dialog on every NavigationStart — it describes the page being left.
    provideNavigationReset(),

    // Required by p-toast, which ToastHelper drives. ConfirmationService is deliberately absent:
    // confirmations run through ConfirmDialogHelper and a plain p-dialog, not p-confirmdialog.
    MessageService,
  ],
};
