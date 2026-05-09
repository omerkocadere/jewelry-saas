import { AbstractControl, FormArray, FormGroup } from '@angular/forms';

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
