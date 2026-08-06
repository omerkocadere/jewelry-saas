import { ChangeDetectorRef, Component, effect, inject, input } from '@angular/core';
import { AbstractControl, ControlContainer, ValidationErrors } from '@angular/forms';
import { MessageModule } from 'primeng/message';
import { merge } from 'rxjs';
import { ReactiveValidationMessage } from './reactive-validation-message';

@Component({
  selector: 'app-reactive-field-errors',
  imports: [MessageModule],
  template: `
    @if (errorMessage; as message) {
      <p-message
        [attr.id]="for() + '-error'"
        severity="error"
        size="small"
        variant="simple"
      >
        {{ message }}
      </p-message>
    }
  `,
})
export class ReactiveFieldErrors {
  private readonly messages = inject(ReactiveValidationMessage);
  private readonly container = inject(ControlContainer, { optional: true });
  private readonly changeDetector = inject(ChangeDetectorRef);

  readonly for = input.required<string>();
  readonly label = input<string>();
  readonly formErrorKeys = input<readonly string[]>([]);
  readonly customMessages = input<Readonly<Record<string, string>>>();

  constructor() {
    effect((onCleanup) => {
      const parent = this.parent;
      const control = parent?.get(this.for());
      if (!parent || !control) return;

      const events =
        this.formErrorKeys().length > 0 ? merge(control.events, parent.events) : control.events;

      const subscription = events.subscribe(() => this.changeDetector.markForCheck());
      onCleanup(() => subscription.unsubscribe());
    });
  }

  protected get errorMessage(): string {
    const parent = this.parent;
    const control = parent?.get(this.for());
    if (!parent || !control || control.disabled) return '';

    const label = this.label() ?? this.formatFieldName(this.for());

    if (control.errors && control.invalid && (control.dirty || control.touched)) {
      return this.messages.resolve(control.errors, label, this.customMessages());
    }

    const errors = this.formErrors(parent, control);
    return errors ? this.messages.resolve(errors, label, this.customMessages()) : '';
  }

  private formErrors(parent: AbstractControl, control: AbstractControl): ValidationErrors | null {
    if (!control.dirty && !control.touched) return null;

    const key = this.formErrorKeys().find((errorKey) => parent.hasError(errorKey));
    return key ? { [key]: parent.getError(key) } : null;
  }

  private formatFieldName(name: string): string {
    return name
      .replaceAll(/([A-Z])/g, ' $1')
      .replace(/^./, (character) => character.toUpperCase())
      .trim();
  }

  private get parent(): AbstractControl | null {
    return this.container?.control ?? null;
  }
}
