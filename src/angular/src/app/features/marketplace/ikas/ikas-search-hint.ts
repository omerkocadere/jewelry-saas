import type { IkasOrderListItemDto } from '@core/api/models';
import { phoneDigits } from '@shared/phone';

/** What a row matched that it does not otherwise show. */
export interface SearchHint {
  readonly field: 'phone' | 'email';
  readonly value: string;
}

type Searched = Pick<
  IkasOrderListItemDto,
  'orderNumber' | 'customerName' | 'customerPhone' | 'customerEmail'
>;

/**
 * Lower case without diacritics — "Başak" → "basak", "İrem" → "irem", "Ahıska" → "ahiska" — the text
 * ikas matches a search against. The server folds what it sends the same way (`IkasSearchText.Fold`).
 */
export function fold(text: string): string {
  return text
    .normalize('NFD')
    .replaceAll(/\p{Mn}/gu, '')
    .replaceAll('ı', 'i')
    .toLowerCase();
}

/**
 * Why ikas returned this row, when the row cannot say so itself. ikas's search reads the order number,
 * the names, the phone and the e-mail; a list that shows only the first two leaves "20" looking as if it
 * matched nothing — on the live store, eight of nine such rows had it in the phone. So a word the
 * number and the name do not hold is looked for in the phone (by its digits), then in the e-mail.
 */
export function searchHint(order: Searched, term: string | undefined): SearchHint | null {
  const words = fold((term ?? '').replaceAll('#', ' '))
    .split(/\s+/)
    .filter(Boolean);
  const shown = fold(`${order.orderNumber} ${order.customerName ?? ''}`);
  const unseen = words.filter((word) => !shown.includes(word));
  if (!unseen.length) return null;

  const digits = phoneDigits(order.customerPhone) ?? '';
  const inPhone = (word: string) => /^\d+$/.test(word) && digits.includes(word);
  if (order.customerPhone && unseen.some(inPhone)) {
    return { field: 'phone', value: order.customerPhone };
  }

  const email = fold(order.customerEmail ?? '');
  if (order.customerEmail && unseen.some((word) => email.includes(word))) {
    return { field: 'email', value: order.customerEmail };
  }

  return null;
}
