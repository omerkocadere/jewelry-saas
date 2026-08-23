import {
  metadata,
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
