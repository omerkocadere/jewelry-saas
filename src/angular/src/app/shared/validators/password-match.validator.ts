import { AbstractControl, ValidationErrors } from '@angular/forms';

/**
 * Password Match Validator (Cross-field validation)
 *
 * Validates that password and confirmPassword fields match within a FormGroup.
 * Sets error on BOTH FormGroup and confirmPassword control for optimal UX.
 *
 * **Why setErrors() on confirmPassword control?**
 * - Allows `<app-field-errors for="confirmPassword" />` to display error
 * - Shows error message directly under the confirmPassword input field
 * - No template changes needed (backward compatible)
 * - Better UX: Error appears where user is typing
 *
 * **Angular v21 Compliant:**
 * - Uses immutable patterns (spread operator, destructuring)
 * - No object mutation (no `delete` operator)
 * - Preserves other validation errors
 *
 * @param control - FormGroup containing 'password' and 'confirmPassword' controls
 * @returns ValidationErrors if passwords don't match, null otherwise
 *
 * @example
 * ```typescript
 * this.form = this.fb.group({
 *   password: ['', [Validators.required, Validators.minLength(6)]],
 *   confirmPassword: ['', [Validators.required]]
 * }, { validators: passwordMatchValidator });
 *
 * // Template usage (field-level error display)
 * <app-field-errors for="confirmPassword" label="Şifre Tekrar" />
 * ```
 */
export function passwordMatchValidator(control: AbstractControl): ValidationErrors | null {
  const password = control.get('password');
  const confirmPassword = control.get('confirmPassword');

  // Guard: Return null if controls don't exist
  if (!password || !confirmPassword) {
    return null;
  }

  const passwordsMatch = password.value === confirmPassword.value;

  if (!passwordsMatch) {
    // Set error on confirmPassword control (for field-level error display)
    // Use spread operator to preserve existing errors (immutable pattern)
    const currentErrors = confirmPassword.errors || {};
    confirmPassword.setErrors({
      ...currentErrors,
      passwordMismatch: true,
    });

    // Return error for FormGroup level
    return { passwordMismatch: true };
  }

  // Clean up passwordMismatch error if passwords match (but keep other errors)
  if (confirmPassword.errors?.['passwordMismatch']) {
    // Use destructuring to create new object without passwordMismatch (immutable pattern)
    const { passwordMismatch: _passwordMismatch, ...otherErrors } = confirmPassword.errors;
    confirmPassword.setErrors(Object.keys(otherErrors).length > 0 ? otherErrors : null);
  }

  return null;
}
