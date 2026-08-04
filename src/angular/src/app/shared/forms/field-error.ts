import { Component, computed, inject, input } from '@angular/core';
import { FieldTree } from '@angular/forms/signals';
import { Message } from 'primeng/message';
import { ValidationMessage } from './validation-message';

/**
 * Shows the validation errors of a single Signal Forms field, once the user has touched it.
 *
 * ```html
 * <input pInputText [formField]="form.email" />
 * <app-field-error [field]="form.email" [label]="t('authPage.email')" />
 * ```
 *
 * Always pass `label` on an input: the message names the field ("E-posta alanı zorunludur."), which
 * is what tells the user which of three red fields to look at. Leave it off only on the form-level
 * `<app-field-error [field]="form" />`, where there is no single field to name.
 *
 * Resolving in a `computed` and not in the template: `resolve` runs a Transloco interpolation, and
 * a template call would repeat it on every change-detection pass — this app is zoneless but not
 * OnPush, so every keystroke in the form reaches it.
 */
@Component({
  selector: 'app-field-error',
  imports: [Message],
  template: `
    @for (message of messages(); track $index) {
      <p-message severity="error" size="small" variant="simple">{{ message }}</p-message>
    }
  `,
})
export class FieldError<T> {
  readonly #validation = inject(ValidationMessage);

  readonly field = input.required<FieldTree<T>>();
  readonly label = input<string>();

  protected readonly messages = computed(() => {
    const state = this.field()();
    if (!state.touched() || !state.invalid()) return [];
    return state.errors().map((error) => this.#validation.resolve(error, this.label()));
  });
}
