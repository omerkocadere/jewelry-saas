import { Injectable } from '@angular/core';
import { AbstractControl, ValidationErrors } from '@angular/forms';
import { injectT } from '@core/i18n';

// ============ TYPES & INTERFACES ============

export interface ValidationErrorConfig {
  required?: string;
  email?: string;
  minlength?: string;
  maxlength?: string;
  pattern?: string;
  min?: string;
  max?: string;
  passwordMismatch?: string;
  // Other custom validation keys
  [key: string]: string | undefined;
}

export interface FieldConfig {
  label?: string;
  messages?: ValidationErrorConfig;
}

@Injectable({
  providedIn: 'root',
})
export class ValidationHelper {
  // ============ INJECTIONS ============
  readonly #t = injectT();

  // Maps Angular validation error keys to Transloco translation keys
  private readonly translationKeyMap: Record<string, string> = {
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

  // ============ PUBLIC METHODS ============

  /**
   * Checks if the control is dirty/touched and invalid.
   * Usage: @if (validation.isInvalid(control)) { ... }
   */
  isInvalid(control: AbstractControl | null): boolean {
    return !!(control && control.invalid && (control.dirty || control.touched));
  }

  /**
   * Returns the first error message found for the control.
   */
  getError(control: AbstractControl | null, fieldName: string, config?: FieldConfig): string {
    if (!control?.errors || !this.isInvalid(control)) {
      return '';
    }

    const label = config?.label || this.formatLabel(fieldName);
    return this.getErrorFromErrors(control.errors, label, config);
  }

  /**
   * Returns error message from a specific error object.
   * Useful for getting messages from filtered/specific errors.
   */
  getErrorFromErrors(
    errors: ValidationErrors | null | undefined,
    label: string,
    config?: FieldConfig,
  ): string {
    if (!errors) {
      return '';
    }

    for (const key of Object.keys(errors)) {
      // 1. Check for a custom message from the component
      const customMessage = config?.messages?.[key];
      if (customMessage) {
        return this.formatMessage(customMessage, errors[key], label);
      }

      // 2. Use Transloco for standard validation keys
      const translationKey = this.translationKeyMap[key];
      if (translationKey) {
        return this.#t(translationKey, this.buildTranslocoParams(errors[key], label));
      }
    }

    return this.#t('validation.invalidValue');
  }

  // ============ PRIVATE LOGIC ============

  /**
   * Builds Transloco interpolation params from Angular validation error data + field label.
   * Maps Angular error object structure to JSON template params ({{field}}, {{min}}, {{max}}).
   */
  private buildTranslocoParams(errorData: unknown, label: string): Record<string, unknown> {
    const params: Record<string, unknown> = { field: label };
    if (typeof errorData === 'object' && errorData !== null) {
      const data = errorData as Record<string, unknown>;
      // minlength/maxlength: { requiredLength, actualLength }
      if (data['requiredLength'] !== undefined) {
        params['min'] = data['requiredLength'];
        params['max'] = data['requiredLength'];
      }
      // min/max: { min, actual } / { max, actual }
      if (data['min'] !== undefined) params['min'] = data['min'];
      if (data['max'] !== undefined) params['max'] = data['max'];
    }
    return params;
  }

  /**
   * Formats a custom template string (used for component-provided custom messages).
   * Supports legacy {label}, {requiredLength}, {min}, {max}, {actual} placeholders.
   */
  private formatMessage(template: string, errorData: unknown, label: string): string {
    let msg = template.replace('{label}', label);

    if (typeof errorData === 'object' && errorData !== null) {
      const data = errorData as Record<string, unknown>;
      const toPrimitive = (v: unknown): string | null =>
        typeof v === 'string' || typeof v === 'number' || typeof v === 'boolean' ? String(v) : null;
      const requiredLength = toPrimitive(data['requiredLength']);
      const min = toPrimitive(data['min']);
      const max = toPrimitive(data['max']);
      const actual = toPrimitive(data['actual']);
      if (requiredLength !== null) msg = msg.replace('{requiredLength}', requiredLength);
      if (min !== null) msg = msg.replace('{min}', min);
      if (max !== null) msg = msg.replace('{max}', max);
      if (actual !== null) msg = msg.replace('{actual}', actual);
    }

    return msg;
  }

  private formatLabel(fieldName: string): string {
    // camelCase -> Title Case (userId -> User Id)
    return fieldName
      .replaceAll(/([A-Z])/g, ' $1')
      .replace(/^./, (str) => str.toUpperCase())
      .trim();
  }
}
