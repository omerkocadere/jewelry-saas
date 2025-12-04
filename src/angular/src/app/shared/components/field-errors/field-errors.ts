import { CommonModule } from '@angular/common';
import { Component, input, inject } from '@angular/core';
import { ControlContainer } from '@angular/forms';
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

  for = input.required<string>(); // form control name
  label = input<string>(); // custom label for error messages
  fieldConfig = input<FieldConfig>();

  get control() {
    return this.parentForm?.control?.get(this.for()) || null;
  }

  get isInvalid(): boolean {
    return this.control ? this.formValidation.isInvalid(this.control) : false;
  }

  get errorMessage(): string {
    if (!this.control) return '';

    // Use custom label or fallback to field name
    const fieldLabel = this.label() || this.for();

    return this.formValidation.getError(this.control, fieldLabel, this.fieldConfig());
  }
}
