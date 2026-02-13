import { Injectable } from '@angular/core';
import { AbstractControl, ValidationErrors } from '@angular/forms';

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
  // ============ DEFAULT MESSAGES ============
  private readonly defaultMessages: ValidationErrorConfig = {
    required: '{label} zorunludur.',
    email: 'Lütfen geçerli bir e-posta adresi girin.',
    minlength: 'En az {requiredLength} karakter olmalıdır.',
    maxlength: '{requiredLength} karakterden fazla olamaz.',
    pattern: 'Geçersiz format.',
    min: 'Minimum değer {min} olmalıdır.',
    max: 'Maksimum değer {max} olmalıdır.',
    mismatch: '{label} eşleşmiyor.', // Generic mismatch
    passwordMismatch: 'Şifreler eşleşmiyor.',
    emailMismatch: 'Email adresleri eşleşmiyor.',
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
    // Guard: Return empty string if no errors
    if (!errors) {
      return '';
    }

    // Iterate over validation errors (returns only the first error)
    for (const key of Object.keys(errors)) {
      const messageTemplate = this.findMessageTemplate(key, config?.messages);

      if (messageTemplate) {
        return this.formatMessage(messageTemplate, errors[key], label);
      }
    }

    return `${label} geçersiz.`;
  }

  // ============ PRIVATE LOGIC ============

  private findMessageTemplate(
    errorKey: string,
    customMessages?: ValidationErrorConfig,
  ): string | undefined {
    // 1. First, check for a custom message from the component
    if (customMessages?.[errorKey]) {
      return customMessages[errorKey];
    }
    // 2. If not, check the global default message
    return this.defaultMessages[errorKey];
  }

  private formatMessage(template: string, errorData: any, label: string): string {
    let msg = template.replace('{label}', label);

    // Angular's standard validation error objects:
    // minlength: { requiredLength: 5, actualLength: 3 }
    // min: { min: 10, actual: 5 }

    if (typeof errorData === 'object') {
      if (errorData.requiredLength) {
        msg = msg.replace('{requiredLength}', errorData.requiredLength);
      }
      if (errorData.min) {
        msg = msg.replace('{min}', errorData.min);
      }
      if (errorData.max) {
        msg = msg.replace('{max}', errorData.max);
      }
      if (errorData.actual) {
        msg = msg.replace('{actual}', errorData.actual);
      }
    }

    return msg;
  }

  private formatLabel(fieldName: string): string {
    // camelCase -> Title Case (userId -> User Id)
    return fieldName
      .replaceAll(/([A-Z])/g, ' $1') // Space before capital letter
      .replace(/^./, (str) => str.toUpperCase()) // Capitalize first letter
      .trim();
  }
}
