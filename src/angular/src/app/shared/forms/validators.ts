import { SchemaPath, validate } from '@angular/forms/signals';

/**
 * Fails `path` when its value differs from `other` — password and email confirmation fields. The
 * error lands on the confirmation field, which is where the user can act on it. `kind` needs a
 * matching `validation.{kind}` translation key.
 */
export function matches<T>(path: SchemaPath<T>, other: SchemaPath<T>, kind: string): void {
  validate(path, ({ value, valueOf }) => (value() === valueOf(other) ? undefined : { kind }));
}
