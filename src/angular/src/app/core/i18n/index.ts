export { injectT } from './inject-t';
export type { TranslateFn } from './inject-t';
export { DEFAULT_LANG, LANGUAGE_OPTIONS, LanguageManager } from './language-manager';
export type { SupportedLang } from './language-manager';
// `LanguageSelect` lives in `@shared/ui` — it is used by two features, and exporting a component
// that imports the `@shared/ui` barrel from here made all of `shared/ui` a dependency of every
// `injectT` call site. Its class doc has the rest.
export { languageInterceptor } from './language.interceptor';
export { getPrimeNGTranslation } from './primeng-locale';
export { TranslocoHttpLoader } from './transloco-http.loader';
export { TranslocoTitleStrategy } from './transloco-title.strategy';
