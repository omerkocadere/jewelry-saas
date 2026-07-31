import { Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormArray, FormGroup } from '@angular/forms';

/**
 * Exposes a reactive form control's value as a signal, seeded from the control's CURRENT value.
 *
 * `valueChanges` does not replay, so a plain `toSignal(ctrl.valueChanges)` needs an `initialValue` — and
 * hand-writing that literal at each call site is where this drifts: the literal silently stops matching the day
 * the control's default changes. Reading `control.value` keeps the two in step by construction.
 *
 * Must be called in an injection context (it is a `toSignal` wrapper), i.e. as a field initializer or inside a
 * constructor — the same rule the raw call already had.
 */
export function controlSignal<T>(control: AbstractControl<T>): Signal<T> {
  return toSignal(control.valueChanges, { initialValue: control.value });
}

export function markAllControlsAsDirty(abstractControl: AbstractControl): void {
  // Only update its own state
  abstractControl.markAsDirty({ onlySelf: true });

  // If this is a FormGroup or FormArray, iterate its children as well
  if (abstractControl instanceof FormGroup || abstractControl instanceof FormArray) {
    for (const control of Object.values(abstractControl.controls)) {
      markAllControlsAsDirty(control);
    }
  }
}

/**
 * Returns true when a single form control value should be considered "active" (non-empty).
 * Used by TableState (reset early-return guard) and FilterPanel (active badge count).
 */
export function isFilterValueActive(val: unknown): boolean {
  if (Array.isArray(val)) return val.length > 0;
  if (val === null || val === undefined) return false;
  if (typeof val === 'string') return val.length > 0;
  return true;
}
