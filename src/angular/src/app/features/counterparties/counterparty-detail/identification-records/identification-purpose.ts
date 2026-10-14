import type { VerificationListItemDto } from '@core/api/models';
import type { TranslateFn } from '@core/i18n';

/** What an identification was used for: a fiş, an account collection or payment — or nothing yet. */
export function purposeOf(
  t: TranslateFn,
  record: Pick<
    VerificationListItemDto,
    'saleDocumentId' | 'saleDocumentNo' | 'currentAccountEntryId'
  >,
): string {
  if (record.saleDocumentId !== null) {
    return t('identification.records.forFis', {
      number: record.saleDocumentNo ?? record.saleDocumentId,
    });
  }

  return t(
    record.currentAccountEntryId !== null
      ? 'identification.records.forEntry'
      : 'identification.records.unused',
  );
}
