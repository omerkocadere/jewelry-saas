import { Component, inject, input, Signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  ControlContainer,
  StatusChangeEvent,
  TouchedChangeEvent,
  ValueChangeEvent,
} from '@angular/forms';
import { combineLatest, filter, map, merge, of, startWith, switchMap } from 'rxjs';
import { MessageModule } from 'primeng/message';
import { ValidationMessage } from './validation-message';

@Component({
  selector: 'app-field-errors',
  template: `
    @if (errorMessage()) {
      <p-message severity="error" size="small" variant="simple">
        {{ errorMessage() }}
      </p-message>
    }
  `,
  imports: [MessageModule],
})
export class FieldErrors {
  private readonly resolver = inject(ValidationMessage);
  private readonly parentForm = inject(ControlContainer, { optional: true });

  readonly for = input.required<string>();
  readonly label = input<string>();
  readonly formErrorKeys = input<string[]>([]);
  readonly customMessages = input<Record<string, string>>();

  protected readonly errorMessage: Signal<string>;

  constructor() {
    // Capture parent once — it's stable for the lifetime of the component.
    const parent = this.parentForm?.control ?? null;

    // Reactively derive the error message signal:
    //   combineLatest re-triggers when 'for' or 'formErrorKeys' inputs change.
    //   switchMap switches to a fresh event stream for the new control.
    //   startWith(null) forces an immediate evaluation on first subscription
    //   (handles edit dialogs that open with a pre-touched/pre-invalid form).
    //   toSignal wires the observable back into Angular's signal graph —
    //   no manual subscribe/unsubscribe needed.
    const errorMessage$ = combineLatest([
      toObservable(this.for),
      toObservable(this.formErrorKeys),
    ]).pipe(
      switchMap(([fieldName, keys]) => {
        const ctrl = parent?.get(fieldName) ?? null;
        if (!ctrl || !parent) return of('');

        // ctrl.events catches: value changes, validity changes, and touch-state
        // changes (including propagation from form.markAllAsTouched()).
        const streams = [
          ctrl.events.pipe(
            filter(
              (e) =>
                e instanceof TouchedChangeEvent ||
                e instanceof StatusChangeEvent ||
                e instanceof ValueChangeEvent,
            ),
          ),
        ];

        // Only subscribe to parent when there are form-group-level error keys
        // to watch (e.g. passwordMismatch, netWeightExceedsGrossWeight).
        if (keys.length > 0) {
          streams.push(parent.events.pipe(filter((e) => e instanceof StatusChangeEvent)));
        }

        return merge(...streams).pipe(
          startWith(null),
          map(() => this.resolve(ctrl, parent)),
        );
      }),
    );

    this.errorMessage = toSignal(errorMessage$, { initialValue: '' });
  }

  private resolve(ctrl: AbstractControl, parent: AbstractControl): string {
    const fieldLabel = this.label() ?? this.formatFieldName(this.for());

    // 1. Control-level errors (required, minlength, etc.)
    if (this.resolver.isInvalidAndTouched(ctrl) && ctrl.errors) {
      return this.resolver.resolve(ctrl.errors, fieldLabel, this.customMessages());
    }

    // 2. FormGroup-level errors (passwordMismatch, netWeightExceedsGrossWeight)
    const keys = this.formErrorKeys();
    if (parent.errors && keys.length > 0 && (ctrl.dirty || ctrl.touched)) {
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
