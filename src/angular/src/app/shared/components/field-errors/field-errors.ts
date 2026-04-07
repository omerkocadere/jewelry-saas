import { Component, inject, input } from '@angular/core';
import { ControlContainer } from '@angular/forms';
import { MessageModule } from 'primeng/message';
import { ValidationMessageService } from './validation-message.service';

@Component({
  selector: 'app-field-errors',
  template: `
    @if (isInvalid) {
      <p-message severity="error" size="small" variant="simple">
        {{ errorMessage }}
      </p-message>
    }
  `,
  imports: [MessageModule],
})
export class FieldErrors {
  private readonly resolver = inject(ValidationMessageService);
  private readonly parentForm = inject(ControlContainer, { optional: true });

  readonly for = input.required<string>();
  readonly label = input<string>();
  readonly formErrorKeys = input<string[]>([]);
  readonly customMessages = input<Record<string, string>>();

  // NOTE: Getters are correct here because Angular Reactive Forms are NOT signal-based.
  // AbstractControl properties (.errors, .dirty, .touched) are plain properties,
  // not signals. computed() would only evaluate once and never update.
  // Getters re-evaluate on each change detection cycle, which is what we need.

  get isInvalid(): boolean {
    return this.errorMessage !== '';
  }

  get errorMessage(): string {
    const ctrl = this.parentForm?.control?.get(this.for());
    if (!ctrl) return '';

    const fieldLabel = this.label() || this.formatFieldName(this.for());

    // 1. Control-level errors (e.g. required, minlength)
    if (this.resolver.isInvalidAndTouched(ctrl) && ctrl.errors) {
      return this.resolver.resolve(ctrl.errors, fieldLabel, this.customMessages());
    }

    // 2. FormGroup-level errors (e.g. passwordMismatch, netWeightExceedsGrossWeight)
    const parent = this.parentForm?.control;
    const keys = this.formErrorKeys();
    if (parent?.errors && keys.length > 0 && (ctrl.dirty || ctrl.touched)) {
      const matchingErrors = Object.fromEntries(
        keys.filter((k) => parent.errors![k]).map((k) => [k, parent.errors![k]]),
      );
      if (Object.keys(matchingErrors).length > 0) {
        return this.resolver.resolve(matchingErrors, fieldLabel, this.customMessages());
      }
    }

    return '';
  }

  private formatFieldName(name: string): string {
    return name
      .replaceAll(/([A-Z])/g, ' $1')
      .replace(/^./, (s) => s.toUpperCase())
      .trim();
  }
}
