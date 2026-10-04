import { formatNumber } from '@angular/common';
import { inject, LOCALE_ID, Service } from '@angular/core';
import { ValidationError } from '@angular/forms/signals';
import { injectT } from '@core/i18n';

/**
 * How a number in a message is spelled: with the decimals it has. None forced — a ceiling of 100 is
 * not "100,00" — and none lost: a kur is kept to four places, and "0,02" is another rate than
 * 0,0243. Twenty is not a precision anybody wants; it is past the last decimal any figure here has.
 */
const DECIMALS_AS_THEY_ARE = '1.0-20';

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
 *
 * A number in that bag is printed the way the app's locale prints one — see {@link resolve}.
 */
@Service()
export class ValidationMessage {
  readonly #t = injectT();
  // `LOCALE_ID`, as the money pipes read it: `app.config` provides it from the language in use.
  readonly #locale = inject(LOCALE_ID);

  /**
   * `field` is the label to name in the message. It is optional because form-level errors have no
   * field to name — those are `server` errors, which carry their own `message` and return above.
   *
   * <p><b>A bound is printed as the locale writes a number.</b> Interpolated as it came, it read
   * "Birim fiyat en az 19109.82 olmalıdır" under a line that said "₺19.109,82" — the one figure on
   * the screen in another notation, and the one the seller has to type. Every number the error
   * carries is spelled here (`min`, `max`, `minLength`, `maxLength`, and whatever a rule of the
   * app's own adds), so a new rule still needs its translations and nothing else.</p>
   *
   * <p><b>Anything that is not a number is left as it was handed over.</b> A caller that has
   * already spelled its figure — a quantity with its unit, from the valuable namer — passes a
   * string, and that is also how a rule of the app's own keeps a number out of this: a year, or a
   * code. The built-ins cannot: `min()` and `max()` always carry a number, so the one bound in the
   * app that is not a quantity — the largest id the shortcode utility accepts — is grouped like
   * any other ("2.147.483.647"). Accepted: it is still the figure, on a SuperAdmin screen.</p>
   */
  resolve(error: ValidationError, field?: string): string {
    if (error.message) return error.message;

    const key = `validation.${error.kind}`;
    const text = this.#t(key, { ...this.#parameters(error), field });
    return text === key ? this.#t('validation.invalidValue') : text;
  }

  /** The error as the parameter bag, each number in it spelled for this locale. */
  #parameters(error: ValidationError): Record<string, unknown> {
    return Object.fromEntries(
      Object.entries(error).map(([name, value]) => [
        name,
        typeof value === 'number' && Number.isFinite(value)
          ? formatNumber(value, this.#locale, DECIMALS_AS_THEY_ARE)
          : value,
      ]),
    );
  }
}
