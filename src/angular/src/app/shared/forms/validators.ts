import {
  metadata,
  minError,
  minLength,
  REQUIRED,
  requiredError,
  SchemaPath,
  validate,
} from '@angular/forms/signals';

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
 * `max()` has the same shape from above and is left as it is.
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
 * The rules for a password the user is *authoring* — registration, and the new half of a password
 * change. Mirrors `IdentityServiceExtensions`, whose only active constraint is `RequiredLength = 6`;
 * digits, uppercase and symbols are all switched off there, so no rule for them belongs here.
 *
 * Deliberately not used on a sign-in password: there the value is being matched, not authored, so a
 * length rule would reject a valid older password and advertise the current policy to anyone
 * probing the form.
 */
export function newPassword(path: SchemaPath<string>): void {
  requiredWhenTouched(path);
  minLength(path, 6);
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
