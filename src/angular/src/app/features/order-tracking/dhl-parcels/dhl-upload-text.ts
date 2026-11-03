import { formatDate } from '@angular/common';
import { parseDay } from '@shared/utils/date-range';

/**
 * The days a DHL report covered, short — "1 Eki – 2 Kas" — or null when the upload kept none (a file that named no day,
 * an upload older than the journal). The days are calendar days, read as such: never moved by the reader's clock.
 */
export function reportRange(from: string | null, to: string | null, locale: string): string | null {
  if (!from || !to) return null;
  const day = (value: string) => formatDate(parseDay(value), 'd MMM', locale);
  return `${day(from)} – ${day(to)}`;
}

/** When an upload was made, short: "3 Kas 18:21" — the moment, in the reader's own clock. */
export const uploadedAt = (at: string, locale: string): string =>
  formatDate(at, 'd MMM HH:mm', locale);
