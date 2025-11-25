import { Injectable } from '@angular/core';
import { AbstractControl } from '@angular/forms';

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
  messages?: ValidationErrorConfig; // 'messages' is more understandable than 'errors'
}

@Injectable({
  providedIn: 'root',
})
export class ValidationHelper {
  // ============ DEFAULT MESSAGES ============
  private readonly defaultMessages: ValidationErrorConfig = {
    required: '{label} is required.',
    email: 'Please enter a valid email address.',
    minlength: 'Must be at least {requiredLength} characters.',
    maxlength: 'Must not exceed {requiredLength} characters.',
    pattern: 'Invalid format.',
    min: 'Minimum value is {min}.',
    max: 'Maximum value is {max}.',
    passwordMismatch: 'Passwords do not match.',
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
    const errors = control.errors;

    // Iterate over validation errors (returns only the first error)
    for (const key of Object.keys(errors)) {
      const messageTemplate = this.findMessageTemplate(key, config?.messages);

      if (messageTemplate) {
        return this.formatMessage(messageTemplate, errors[key], label);
      }
    }

    return `${label} is invalid.`;
  }

  // ============ PRIVATE LOGIC ============

  private findMessageTemplate(
    errorKey: string,
    customMessages?: ValidationErrorConfig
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
