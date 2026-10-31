import {
  maxError,
  maxLength,
  metadata,
  minError,
  minLength,
  REQUIRED,
  requiredError,
  SchemaPath,
  validate,
} from '@angular/forms/signals';
import { PASSWORD_MAX_LENGTH, PASSWORD_MIN_LENGTH } from '@core/constants';

/** Angular's own emptiness test for `required`, which it does not export (`signals.mjs:85`). */
function isEmpty(value: unknown): boolean {
  if (typeof value === 'number') return Number.isNaN(value);
  return value === '' || value === false || value == null;
}

/**
 * `required`, whose *error* is held back until the user has been in the field — PrimeNG paints
 * `p-invalid` straight from `invalid()`, so an ungated `required` renders every empty box red on a
 * freshly opened form. Only `required` needs the gate; every other built-in returns early on an
 * empty value. Submission is unaffected: `submit()` marks the whole tree touched before reading
 * validity, so an untouched empty field is touched, invalid, and still blocks the submit.
 *
 * Written out rather than `required(path, { when })`, which gates too much: that overload puts the
 * condition on the `REQUIRED` *metadata* (`signals.mjs:466`), and `FormField` writes the native
 * `required` property from exactly that (`elementAcceptsNativeProperty`). Measured on the login
 * page: both inputs reported `required === false` until blurred, so assistive technology announced
 * every field as optional and native constraint UI stayed off. The metadata is unconditional here;
 * only the error waits.
 */
export function requiredWhenTouched<T>(path: SchemaPath<T>): void {
  metadata(path, REQUIRED, () => true);
  validate(path, ({ state, value }) =>
    state.touched() && isEmpty(value()) ? requiredError() : undefined,
  );
}

/**
 * `requiredWhenTouched` for a field that is only required in some shapes of the form — the coin a
 * tender needs when it is sarrafiye, the bank account a havale needs.
 *
 * The gate matters for the same reason as {@link requiredWhenTouched}: PrimeNG paints `p-invalid`
 * straight from `invalid()`, so a bare conditional `validate` turns the select red the moment the
 * dialog opens on that shape, before anyone has been near it.
 *
 * `kind` needs a matching `validation.{kind}` translation key.
 */
export function requiredWhen<T>(path: SchemaPath<T>, when: () => boolean, kind: string): void {
  metadata(path, REQUIRED, when);
  validate(path, ({ state, value }) =>
    when() && state.touched() && isEmpty(value()) ? { kind } : undefined,
  );
}

/**
 * A lower bound on a number box that **refuses** a figure under it — where Angular's `min()` lets
 * the box rewrite the figure and then validates the rewritten one.
 *
 * `min()` does two things. It validates, and it publishes the bound as the field's `MIN`; the
 * `[formField]` directive then writes that into any control with a `min` input ("the FormField
 * directive passes these values to your control" — `cvaControlCreate` → `setInputOnDirectives`).
 * PrimeNG's `InputNumber` has one and treats it as a clamp: as focus leaves the box, and on Enter
 * or Tab, a figure under it is replaced by the bound (`validateValue`) and the form is told the
 * bound. So the validator only ever saw a figure that already passed, and the bound's message
 * could not be reached by typing. A seller who typed 0 for a piece with no label got a line at
 * ₺0,01; one who typed under their floor got a line at the floor — a price nobody typed, saved by
 * the same tap.
 *
 * This is the validator alone. The error is `min()`'s own (`minError`), so `validation.min` reads
 * it exactly as before and names the same bound; the control is handed nothing, and a typed figure
 * stays what was typed. What the box itself refuses is its template's to say: `[min]="0"` there
 * keeps the minus sign out, and cannot move a figure, because none can be typed under it.
 *
 * `least` may be a function, read each time the field is validated, for a bound that depends on
 * what the form is open on — a seller's floor under one piece's label.
 *
 * `max()` has the same shape from above: see {@link atMost}.
 */
export function atLeast<T extends number | null>(
  path: SchemaPath<T>,
  least: number | (() => number),
): void {
  validate(path, ({ value }) => {
    const typed = value();
    if (typed === null || Number.isNaN(typed)) return undefined;

    const bound = typeof least === 'function' ? least() : least;

    return typed < bound ? minError(bound) : undefined;
  });
}

/**
 * An upper bound on a number box that **refuses** a figure over it — {@link atLeast} from the other
 * end, for the same reason.
 *
 * `max()` publishes its bound as the field's `MAX`, `[formField]` writes that into the control's
 * `max` input, and PrimeNG's `InputNumber` clamps to it exactly as it does to `min`: as focus
 * leaves the box, and on Enter or Tab, a figure over the bound is replaced by the bound and the
 * form is told the bound. A commission typed as 150 was saved as 99,99, and a price with a digit
 * too many as the most the server takes — figures nobody typed, with nothing said.
 *
 * This is the validator alone, returning `max()`'s own error (`maxError`), so `validation.max`
 * reads it as before and names the same bound. The control is handed nothing: the box shows the
 * figure as it was typed, however long, and the form refuses it. A template `[max]` would be the
 * same clamp by another door, so a box bound with `[formField]` carries none.
 *
 * `most` may be a function, read each time the field is validated, as `least` may.
 */
export function atMost<T extends number | null>(
  path: SchemaPath<T>,
  most: number | (() => number),
): void {
  validate(path, ({ value }) => {
    const typed = value();
    if (typed === null || Number.isNaN(typed)) return undefined;

    const bound = typeof most === 'function' ? most() : most;

    return typed > bound ? maxError(bound) : undefined;
  });
}

/**
 * The rules for a password the user is *authoring* — every form that sets one. The server's
 * `PasswordRules`, through `password.constants`: at least the floor (Identity's only active
 * constraint; digits, uppercase and symbols are all switched off, so no rule for them belongs here)
 * and at most the longest the login accepts, so no form sets a password nobody could sign in with.
 *
 * Deliberately not used on a sign-in password: there the value is being matched, not authored, so a
 * length rule would reject a valid older password and advertise the current policy to anyone
 * probing the form.
 */
export function newPassword(path: SchemaPath<string>): void {
  requiredWhenTouched(path);
  minLength(path, PASSWORD_MIN_LENGTH);
  maxLength(path, PASSWORD_MAX_LENGTH);
}

/**
 * Fails `path` when its value differs from `other` — the password confirmation fields. The error
 * lands on the confirmation, which is where the user can act on it. `kind` needs a matching
 * `validation.{kind}` translation key.
 *
 * An empty confirmation is left to `required`, which is how every Angular built-in treats emptiness.
 * Without that, typing the password above would turn the untouched confirmation below it red.
 */
export function matches<T>(path: SchemaPath<T>, other: SchemaPath<T>, kind: string): void {
  validate(path, ({ value, valueOf }) => {
    const confirmation = value();
    if (confirmation === '' || confirmation === null || confirmation === undefined)
      return undefined;
    return confirmation === valueOf(other) ? undefined : { kind };
  });
}
