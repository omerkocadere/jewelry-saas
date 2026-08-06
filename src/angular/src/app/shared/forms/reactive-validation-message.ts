import { Injectable } from '@angular/core';
import { ValidationErrors } from '@angular/forms';
import { injectT } from '@core/i18n';

const TRANSLATION_KEYS: Readonly<Record<string, string>> = {
  required: 'validation.required',
  email: 'validation.email',
  minlength: 'validation.minLength',
  maxlength: 'validation.maxLength',
  pattern: 'validation.pattern',
  min: 'validation.min',
  max: 'validation.max',
  // Spelled out, not assembled from fragments: the same key is the `kind` that `matches()` emits in
  // three signal forms, and a key nothing can grep is a key nothing can safely rename.
  passwordMismatch: 'validation.passwordMismatch',
};

/**
 * The reactive-forms half of validation messaging, kept apart from the `ValidationMessage` beside it:
 * the two cannot share an implementation, because Angular reports `minlength`/`maxlength` while Signal
 * Forms reports `minLength`/`maxLength`.
 *
 * The `Reactive` prefix names the API it serves, not a verdict on it — it is the supported path for
 * every screen still on `FormGroup`, and it is what keeps `ReactiveFieldErrors` from reading as a
 * typo of Signal Forms' `FieldError`. This file and `reactive-field-errors.ts` are deleted together
 * when the last of those screens is migrated (`docs/SIGNAL-FORMS-MIGRATION.md` tracks which remain).
 */
@Injectable({ providedIn: 'root' })
export class ReactiveValidationMessage {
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

    // `minLength` / `maxLength` mirror `min` / `max` because the translations are named after the
    // Signal Forms error fields. Drop this alias once the last screen leaves this component.
    return {
      field,
      ...(length !== undefined && {
        min: length,
        max: length,
        minLength: length,
        maxLength: length,
      }),
      ...(error['min'] !== undefined && { min: error['min'] }),
      ...(error['max'] !== undefined && { max: error['max'] }),
    };
  }
}
