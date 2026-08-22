/**
 * The one support number and the one way to build a link to it.
 *
 * Separate from {@link WhatsappButton} because WhatsApp is not just the support icon any more: with no
 * payment gateway, it is also the checkout — a jeweler asks for credits there and the number is minted by
 * hand afterwards. Two callers, so the number and the URL shape live in one place rather than the button
 * growing inputs to serve a job that is not its own.
 *
 * Deliberately a function and not a component input: the credit CTA needs the package named IN the message,
 * so the vendor opens the chat already knowing what was asked for.
 */

/** wa.me format: country code + number, no leading + or 0. */
export const SUPPORT_WHATSAPP_NUMBER = '905523409795';

/** Turkey. Applied only to a number that is recognisably a local one — see {@link toWaMeNumber}. */
const TURKEY_CODE = '90';

/** Trunk zero plus the subscriber digits — how a Turkish number is stored and dictated. */
const LOCAL_LENGTH = 11;

/**
 * A phone number in the form wa.me wants: digits only, country code first, no `+` and no trunk zero.
 *
 * `05321112233` is what the counter types and what the server stores, and handing wa.me that opens
 * a chat with nobody. Only a recognisably Turkish local number gets the country code put back —
 * anything else is passed through as typed, because guessing a country code opens someone else's
 * conversation.
 */
function toWaMeNumber(phone: string): string {
  const digits = phone.replace(/\D/g, '');

  return digits.length === LOCAL_LENGTH && digits.startsWith('0')
    ? TURKEY_CODE + digits.slice(1)
    : digits;
}

/** A wa.me link to `phone`, optionally with `message` pre-typed. */
export function whatsappUrl(phone: string, message?: string): string {
  const query = message ? `?text=${encodeURIComponent(message)}` : '';

  return `https://wa.me/${toWaMeNumber(phone)}${query}`;
}

/** The support conversation — one caller of {@link whatsappUrl}, not a second link shape. */
export function whatsappSupportUrl(message: string): string {
  return whatsappUrl(SUPPORT_WHATSAPP_NUMBER, message);
}
