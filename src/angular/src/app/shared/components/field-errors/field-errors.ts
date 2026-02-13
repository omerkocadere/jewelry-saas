import { CommonModule } from '@angular/common';
import { Component, input, inject } from '@angular/core';
import { AbstractControl, ControlContainer } from '@angular/forms';
import { MessageModule } from 'primeng/message';
import { ValidationHelper, FieldConfig } from './validation.helper';

@Component({
  selector: 'app-field-errors',
  template: `
    @if (isInvalid) {
      <p-message severity="error" size="small" variant="simple">
        {{ errorMessage }}
      </p-message>
    }
  `,
  imports: [CommonModule, MessageModule],
})
export class FieldErrors {
  private readonly formValidation = inject(ValidationHelper);
  private readonly parentForm = inject(ControlContainer, { optional: true });

  // Inputs
  for = input.required<string>(); // form control name
  label = input<string>(); // custom label for error messages
  fieldConfig = input<FieldConfig>();

  /**
   * Form-level error keys to display on this field.
   * Only errors matching these keys will be shown from the parent FormGroup.
   * @example
   * <app-field-errors
   *   for="confirmPassword"
   *   [formErrorKeys]="['passwordMismatch']"
   * />
   */
  formErrorKeys = input<string[]>([]);

  // NOTE: Getters are correct here because Angular Reactive Forms are NOT signal-based.
  // AbstractControl properties (.errors, .dirty, .touched) are plain properties,
  // not signals. computed() would only evaluate once and never update.
  // Getters re-evaluate on each change detection cycle, which is what we need.

  get control() {
    return this.parentForm?.control?.get(this.for()) || null;
  }

  get isInvalid(): boolean {
    const ctrl = this.control;

    // Check control-level validation
    if (ctrl && this.formValidation.isInvalid(ctrl)) {
      return true;
    }

    // Check FormGroup-level cross-field validation
    // CRITICAL UX FIX: Only show form-level errors if THIS control has been interacted with
    // Example: Don't show "passwords don't match" on confirmPassword until user touches it
    const parent = this.parentForm?.control;
    const errorKeys = this.formErrorKeys();

    if (ctrl && parent && errorKeys.length > 0) {
      // Require BOTH: FormGroup has the error AND this control is dirty/touched
      const controlInteracted = ctrl.dirty || ctrl.touched;
      if (controlInteracted && errorKeys.some((key) => parent.errors?.[key])) {
        return true;
      }
    }

    return false;
  }

  get errorMessage(): string {
    const ctrl = this.control;
    if (!ctrl) return '';

    const fieldLabel = this.label() || this.for();

    // Check control-level errors first
    const controlError = this.formValidation.getError(ctrl, fieldLabel, this.fieldConfig());
    if (controlError) return controlError;

    // Check FormGroup-level cross-field validation errors
    return this.getFormLevelError(ctrl, fieldLabel);
  }

  private getFormLevelError(ctrl: AbstractControl, fieldLabel: string): string {
    const parent = this.parentForm?.control;
    const errorKeys = this.formErrorKeys();

    // Guard: No form-level errors to check
    if (!parent || errorKeys.length === 0) return '';

    // Guard: Control must be interacted with to show form-level errors
    const controlInteracted = ctrl.dirty || ctrl.touched;
    if (!controlInteracted) return '';

    // Find the first matching form-level error
    for (const key of errorKeys) {
      if (parent.errors?.[key]) {
        const specificError = { [key]: parent.errors[key] };
        const formError = this.formValidation.getErrorFromErrors(
          specificError,
          fieldLabel,
          this.fieldConfig(),
        );
        if (formError) return formError;
      }
    }

    return '';
  }
}
