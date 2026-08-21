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

/** A wa.me link that opens the chat with `message` pre-typed. */
export function whatsappSupportUrl(message: string): string {
  return `https://wa.me/${SUPPORT_WHATSAPP_NUMBER}?text=${encodeURIComponent(message)}`;
}
