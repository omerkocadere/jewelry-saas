import { FormField, FormRoot } from '@angular/forms/signals';
import { FieldError } from './field-error';
import { ResetOnDialogClose } from './reset-on-dialog-close';

// The next two look like dead exports — nothing imports them by name. Deleting them fails the
// production build with NG3004 x7 while `tsc` and lint stay green.
//
// Why: consumers reach `SIGNAL_FORM` through the *alias* `@shared/forms`, so AOT treats that alias
// as the owning module of the array's members and will only emit
// `import { FieldError } from '@shared/forms'` into each consumer — it never falls back to a
// relative path. Verified by leaving these off and switching one consumer to
// `'../../../shared/forms'`: that file alone stopped erroring, the other six did not.
export { FieldError } from './field-error';
export { ResetOnDialogClose } from './reset-on-dialog-close';
export { submitToApi } from './submit-to-api';

// The reactive-forms counterpart to `FieldError`, for the screens still on `FormGroup`. Published
// here for the same reason as everything else — seven features were reaching past the barrel by
// file path, which is exactly what the barrel exists to stop. Goes when the last of them migrates.
export { ReactiveFieldErrors } from './reactive-field-errors';
export { matches, newPassword, requiredWhenTouched } from './validators';

/**
 * Everything a signal-form template binds. Import this, never the four pieces: {@link
 * ResetOnDialogClose} has no binding of its own, so a dialog that omits it looks correct and quietly
 * reopens showing "required" on blank inputs.
 */
export const SIGNAL_FORM = [FormRoot, FormField, FieldError, ResetOnDialogClose];
