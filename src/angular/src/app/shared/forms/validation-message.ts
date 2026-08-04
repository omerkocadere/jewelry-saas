import { Service } from '@angular/core';
import { ValidationError } from '@angular/forms/signals';
import { injectT } from '@core/i18n';

/**
 * Translates a validation error at display time.
 *
 * Resolved here rather than in the schema because `ValidationError.message` is a plain string:
 * baking `t()` into `required(path.x, { message })` would freeze that text in whichever language
 * was active when the form was built.
 *
 * The key is `validation.{kind}` by convention, so a new rule needs its three translations and
 * nothing else — the registry this replaces listed ten entries that all did exactly that, and
 * forgetting to add the eleventh degraded the message silently. Transloco hands back the key when
 * it has no entry, which is what makes an unmapped kind fall through to the generic text.
 *
 * The error object is the parameter bag: translation placeholders are named after the fields the
 * error classes already carry (`MinValidationError.min`, `MaxLengthValidationError.maxLength`, …),
 * plus `field` for the label — "Marka Adı alanı zorunludur." says more than "Bu alan zorunludur."
 * when three fields go red at once.
 */
@Service()
export class ValidationMessage {
  readonly #t = injectT();

  /**
   * `field` is the label to name in the message. It is optional because form-level errors have no
   * field to name — those are `server` errors, which carry their own `message` and return above, or
   * `requestFailed`, whose text has no `{{field}}` placeholder.
   */
  resolve(error: ValidationError, field?: string): string {
    if (error.message) return error.message;

    const key = `validation.${error.kind}`;
    const text = this.#t(key, { ...error, field });
    return text === key ? this.#t('validation.invalidValue') : text;
  }
}
