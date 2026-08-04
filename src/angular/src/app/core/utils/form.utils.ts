import { Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormGroup } from '@angular/forms';
import { map } from 'rxjs';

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

/**
 * A FormGroup's raw value as a signal. Use it to feed a filter form into
 * `TableState.connectSource({ criteria })`.
 *
 * Raw value, because `valueChanges` drops disabled controls and filters still need them.
 * Call it in an injection context (field initializer or constructor).
 */
export function rawValueSignal<T extends FormGroup>(form: T): Signal<ReturnType<T['getRawValue']>> {
  const raw = () => form.getRawValue() as ReturnType<T['getRawValue']>;
  return toSignal(form.valueChanges.pipe(map(raw)), { initialValue: raw() });
}

/**
 * Returns true when a single form control value should be considered "active" (non-empty).
 * Used by TableState for the filter badge count.
 */
export function isFilterValueActive(val: unknown): boolean {
  if (Array.isArray(val)) return val.length > 0;
  if (val === null || val === undefined) return false;
  if (typeof val === 'string') return val.length > 0;
  return true;
}
