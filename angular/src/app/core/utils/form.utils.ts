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
