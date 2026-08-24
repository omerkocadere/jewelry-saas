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

/**
 * A phone number in the form wa.me wants: digits only, country code first, no `+`.
 *
 * A customer's number is stored as E.164 (`+905321112233`), so this is the `+` and nothing else —
 * the country code is already there. The old rule that put `90` back on an eleven-digit local
 * number is gone with the local storage format that needed it; the one number still written by
 * hand is {@link SUPPORT_WHATSAPP_NUMBER}, which is kept in the same shape for the same reason.
 *
 * Stripping every non-digit rather than just the `+`: a card written before E.164 may still hold a
 * grouped number, and wa.me takes digits only.
 */
function toWaMeNumber(phone: string): string {
  return phone.replace(/\D/g, '');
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
