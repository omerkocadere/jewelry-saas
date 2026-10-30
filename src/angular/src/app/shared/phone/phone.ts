import { parsePhoneNumberFromString } from 'libphonenumber-js';

/**
 * Everything this app does with a phone number: strip a mask before the wire, and spell a stored
 * number for the eye.
 *
 * <p>Two jobs, and they used to sit in two folders under the same name — `utils/phone.ts` and
 * `pipes/phone.pipe.ts` — which reads as one thing written twice. It is not: one goes towards the
 * API and the other towards the screen. They belong together because they are the two ends of the
 * same rule, and a change to how the tenant writes a number touches both.</p>
 */

/**
 * Strips mask formatting from a phone field before it reaches the API.
 *
 * The backend stores and returns bare digits — the UI adds the `(555) 123-4567` shape purely for
 * display (see the `mask` pipe on the user and tenant lists). We bind the directive form,
 * `[pInputMask]`, whose inputs are only the mask and its parsing options: there is no `unmask`
 * among them, so the control receives the *formatted* string and the digits have to be recovered at
 * the boundary. (The `p-inputmask` component does still carry `unmask`, so switching to it is the
 * alternative — at the cost of a component where every other field here is a native input.)
 *
 * "No phone" is `null` for every caller — the three commands that take one all declare
 * `phoneNumber: string | null` and their validators skip an empty value. A call site that maps this
 * back to `''` makes "is this phone set?" two different questions depending on which dialog saved.
 */
export function phoneDigits(value: string | null | undefined): string | null {
  return value?.replace(/\D/g, '') || null;
}

/**
 * Whether a typed phone is whole enough to ask the server about — the customer it belongs to. The server's rule:
 * a Turkish number has ten digits; a foreign one, written with + or 00 and its country code, from eight.
 */
export function isWholePhone(value: string): boolean {
  const typed = value.trim();
  const digits = phoneDigits(typed) ?? '';
  if (typed.startsWith('+')) return digits.length >= 8;
  if (typed.startsWith('00')) return digits.length - 2 >= 8;
  return digits.length >= 10;
}

/**
 * A stored E.164 number (`+905321112233`) as the tenant writes it: `532 111 22 33`.
 *
 * A local number is the international format with the country code taken off: libphonenumber's
 * national format carries the trunk zero — `0532 …`, `(0380) …` for a landline — and nobody here
 * writes it. Taking the code off rather than editing the zero out leaves every group where the
 * library put it. A foreign number keeps its code, so the country stays visible. Verbatim when it
 * will not parse, which is data written before E.164.
 *
 * Exported as a function too: the edit dialog seeds its box with it, and the row and the box have to
 * read the same.
 */
export function formatPhone(e164: string | null | undefined): string {
  if (!e164) return '';

  const parsed = parsePhoneNumberFromString(e164);
  if (!parsed) return e164;

  const international = parsed.formatInternational();

  return parsed.country === 'TR'
    ? international.replace(`+${parsed.countryCallingCode} `, '')
    : international;
}
