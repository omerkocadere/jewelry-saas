import { EnvironmentProviders, makeEnvironmentProviders } from '@angular/core';
import { provideTransloco, Translation, TranslocoLoader } from '@jsverse/transloco';
import { of } from 'rxjs';
import { DEFAULT_LANG } from './language-manager';

/**
 * Transloco for a `TestBed`, so a spec can render a component that calls {@link injectT} — which is
 * most of them, and now includes `AppDialog` for its Cancel label.
 *
 * Translations are supplied inline rather than loaded from `public/assets/i18n`: a spec asserting on
 * a label wants a value it can see in the same file, and going through the real HTTP loader would
 * make every dialog test depend on a fetch and on copy nobody is testing.
 *
 * ```ts
 * TestBed.configureTestingModule({ providers: [provideTranslocoTesting({ 'common.cancel': 'Cancel' })] });
 * ```
 *
 * With no map, `t('x.y')` returns the key. That is usually what a spec wants: it makes the assertion
 * about *which* key was used, not about the wording, which is free to change.
 */
export function provideTranslocoTesting(translations: Translation = {}): EnvironmentProviders {
  class InlineLoader implements TranslocoLoader {
    getTranslation() {
      return of(translations);
    }
  }

  return makeEnvironmentProviders([
    provideTransloco({
      config: {
        availableLangs: [DEFAULT_LANG],
        defaultLang: DEFAULT_LANG,
        fallbackLang: DEFAULT_LANG,
        reRenderOnLangChange: false,
        prodMode: true,
        missingHandler: { useFallbackTranslation: false, allowEmpty: true, logMissingKey: false },
      },
      loader: InlineLoader,
    }),
  ]);
}
