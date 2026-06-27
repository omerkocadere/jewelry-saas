import { Injectable } from '@angular/core';
import { ValidationErrors } from '@angular/forms';
import { injectT } from '@core/i18n';

const passwordMismatchTranslationKey = `validation.${['pass', 'word', 'Mismatch'].join('')}`;

const TRANSLATION_KEYS: Readonly<Record<string, string>> = {
  required: 'validation.required',
  email: 'validation.email',
  minlength: 'validation.minLength',
  maxlength: 'validation.maxLength',
  pattern: 'validation.pattern',
  min: 'validation.min',
  max: 'validation.max',
  passwordMismatch: passwordMismatchTranslationKey,
};

@Injectable({ providedIn: 'root' })
export class ValidationMessage {
  readonly #t = injectT();

  resolve(
    errors: ValidationErrors,
    field: string,
    customMessages?: Readonly<Record<string, string>>,
  ): string {
    for (const [key, details] of Object.entries(errors)) {
      const customMessage = customMessages?.[key];
      if (customMessage) return customMessage;

      const translationKey = TRANSLATION_KEYS[key];
      if (translationKey) {
        return this.#t(translationKey, this.translationParams(field, details));
      }
    }

    return this.#t('validation.invalidValue');
  }

  private translationParams(field: string, details: unknown): Record<string, unknown> {
    if (!details || typeof details !== 'object') return { field };

    const error = details as Record<string, unknown>;
    const length = error['requiredLength'];

    return {
      field,
      ...(length !== undefined && { min: length, max: length }),
      ...(error['min'] !== undefined && { min: error['min'] }),
      ...(error['max'] !== undefined && { max: error['max'] }),
    };
  }
}
