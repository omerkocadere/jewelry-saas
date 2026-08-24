import { Pipe, type PipeTransform } from '@angular/core';
import { parsePhoneNumberFromString } from 'libphonenumber-js';

/**
 * A stored E.164 number (`+905321112233`) as the shop writes it: `532 111 22 33`.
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

@Pipe({ name: 'phone' })
export class PhonePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatPhone(value);
  }
}
