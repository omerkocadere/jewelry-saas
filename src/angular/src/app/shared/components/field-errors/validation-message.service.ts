import { Injectable } from '@angular/core';
import { AbstractControl, ValidationErrors } from '@angular/forms';
import { injectT } from '@core/i18n';

@Injectable({ providedIn: 'root' })
export class ValidationMessageService {
  readonly #t = injectT();

  /** Angular error key → translation key */
  private readonly translationKeys: Record<string, string> = {
    required: 'validation.required',
    email: 'validation.email',
    minlength: 'validation.minLength',
    maxlength: 'validation.maxLength',
    pattern: 'validation.pattern',
    min: 'validation.min',
    max: 'validation.max',
    passwordMismatch: 'validation.passwordMismatch',
    emailMismatch: 'validation.email',
  };

  /** Whether the control has been interacted with and is invalid. */
  isInvalidAndTouched(control: AbstractControl): boolean {
    return control.invalid && (control.dirty || control.touched);
  }

  /**
   * Resolves the first error from a ValidationErrors object to a display message.
   * Priority: customMessages > translationKeys > generic fallback.
   */
  resolve(
    errors: ValidationErrors,
    fieldLabel: string,
    customMessages?: Record<string, string>,
  ): string {
    for (const key of Object.keys(errors)) {
      // 1. Component-provided custom message (already translated)
      if (customMessages?.[key]) return customMessages[key];

      // 2. Standard translation
      const translationKey = this.translationKeys[key];
      if (translationKey) {
        return this.#t(translationKey, this.buildParams(errors[key], fieldLabel));
      }
    }

    // 3. Generic fallback
    return this.#t('validation.invalidValue');
  }

  private buildParams(errorData: unknown, field: string): Record<string, unknown> {
    const params: Record<string, unknown> = { field };

    if (typeof errorData === 'object' && errorData !== null) {
      const data = errorData as Record<string, unknown>;
      if (data['requiredLength'] !== undefined) {
        params['min'] = data['requiredLength'];
        params['max'] = data['requiredLength'];
      }
      if (data['min'] !== undefined) params['min'] = data['min'];
      if (data['max'] !== undefined) params['max'] = data['max'];
    }

    return params;
  }
}
