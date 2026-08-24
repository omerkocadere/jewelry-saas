import { Pipe, type PipeTransform } from '@angular/core';

/**
 * One shape for a phone number, on screen and in the box it is typed into.
 *
 * The server stores a Turkish number as `05321112233` — see `Domain/Customers/PhoneNumbers.cs`,
 * where the trunk zero is what the unique index compares. Nobody reads it that way, so both the
 * mask and the pipe here work in the ten subscriber digits the counter actually dictates and let
 * `PhoneNumbers.Normalize` put the zero back on save. The rule is not repeated on this side: strip
 * a leading zero, and the server's own "ten digits, no zero" branch restores it.
 *
 * A foreign number is deliberately left alone in both directions. The server keeps those as typed
 * because guessing a country code merges two people who are not the same, and grouping one by
 * Turkish rules would render a number nobody recognises.
 */

/**
 * What the counter types: ten subscriber digits, no trunk zero, in `532 111 22 33` groups.
 *
 * PrimeNG's alphabet — `9` is a digit slot, `a` a letter, `*` either. The `[pInputMask]` directive
 * leaves the *masked* text in the model (only the component form has `unmask`), which is why
 * {@link formatPhone} both renders a row and seeds the box: one function, one shape, and the
 * server's `Normalize` strips the spaces on the way in.
 */
export const TURKISH_PHONE_MASK = '999 999 99 99';

/** The stored shape of a Turkish number — trunk zero plus ten subscriber digits. */
const TURKISH_LOCAL = /^0\d{10}$/;

/** True when the number is one {@link TURKISH_PHONE_MASK} can hold. A foreign number is not. */
export function isTurkishLocal(value: string | null | undefined): boolean {
  return value !== null && value !== undefined && TURKISH_LOCAL.test(value);
}

/**
 * The ten subscriber digits a masked input binds to, or `null` when the number is foreign and so
 * belongs in a plain box.
 */
export function toSubscriber(value: string | null | undefined): string | null {
  return isTurkishLocal(value) ? value!.slice(1) : null;
}

/** A stored number as it is read aloud: `532 111 22 33`. A foreign one comes back untouched. */
export function formatPhone(value: string | null | undefined): string {
  const s = toSubscriber(value);
  if (s === null) return value ?? '';
  return `${s.slice(0, 3)} ${s.slice(3, 6)} ${s.slice(6, 8)} ${s.slice(8)}`;
}

@Pipe({ name: 'phone' })
export class PhonePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatPhone(value);
  }
}
