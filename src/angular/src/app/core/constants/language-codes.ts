/**
 * Supported display language codes (ISO 639-1).
 * Use these constants everywhere a language code string is required
 * to eliminate magic strings and ensure compile-time safety.
 *
 * Must stay in sync with LanguageCodes.cs in the backend Domain layer.
 */
export const LANGUAGE_CODES = {
  Turkish: 'tr',
  English: 'en',
  German: 'de',
} as const;

/**
 * Fallback language used when the user has no saved preference or the
 * browser language is unsupported. English is the universal SaaS default.
 */
export const DEFAULT_LANGUAGE = LANGUAGE_CODES.English;

/** Union type of all supported language code values. */
export type LanguageCode = (typeof LANGUAGE_CODES)[keyof typeof LANGUAGE_CODES];

/** Array of all supported language codes. */
export const ALL_LANGUAGES: readonly LanguageCode[] = [
  LANGUAGE_CODES.Turkish,
  LANGUAGE_CODES.English,
  LANGUAGE_CODES.German,
];
