import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

/**
 * Match Validator (Cross-field validation)
 *
 * Angular v21 best practice: Pure function validator for FormGroup-level validation.
 * Compares two form controls to ensure their values match.
 *
 * **Why FormGroup-level validation?**
 * - Follows Angular official pattern (see https://angular.dev/guide/forms/form-validation)
 * - Pure function with no side effects (doesn't mutate controls)
 * - Reusable for any two fields (password, email, phone, etc.)
 * - FieldErrors component handles both control and form-level errors
 *
 * @param controlName1 - First control name (e.g., 'password', 'email')
 * @param controlName2 - Second control name (e.g., 'confirmPassword', 'confirmEmail')
 * @param errorKey - Optional error key (defaults to 'mismatch'). Use specific keys like 'passwordMismatch' or 'emailMismatch' for better semantics.
 * @returns ValidatorFn that returns ValidationErrors if values don't match, null otherwise
 *
 * @example
 * ```typescript
 * // Password matching
 * this.form = this.fb.group({
 *   password: ['', [Validators.required, Validators.minLength(6)]],
 *   confirmPassword: ['', [Validators.required]]
 * }, { validators: matchValidator('password', 'confirmPassword', 'passwordMismatch') });
 *
 * // Email matching
 * this.form = this.fb.group({
 *   email: ['', [Validators.required, Validators.email]],
 *   confirmEmail: ['', [Validators.required]]
 * }, { validators: matchValidator('email', 'confirmEmail', 'emailMismatch') });
 *
 * // Template usage (displays FormGroup error on confirm field)
 * <app-field-errors 
 *   for="confirmPassword" 
 *   label="Şifre Tekrar" 
 *   [formErrorKeys]="['passwordMismatch']" 
 * />
 * ```
 */
export function matchValidator(
  controlName1: string,
  controlName2: string,
  errorKey: string = 'mismatch',
): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const control1 = control.get(controlName1);
    const control2 = control.get(controlName2);

    // Guard: Return null if controls don't exist
    if (!control1 || !control2) {
      return null;
    }

    // Return error with specified key if values don't match
    return control1.value === control2.value ? null : { [errorKey]: true };
  };
}
