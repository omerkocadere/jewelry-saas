import type { SaleDocumentDto } from '@core/api/models';

/**
 * What the owner reads on a fiş about the customer's identification (Tedbirler Yön. md. 5): that it was taken, and that
 * the seller marked earlier transactions as not linked — never who the customer is. For the owner alone: the rest of
 * the counter has no use for it, and the owner's review of a held transaction starts from it.
 *
 * <p>Message keys, in the order they are read; empty for anyone else and for a fiş that needed neither.</p>
 */
export function identificationNotes(
  sale: Pick<SaleDocumentDto, 'identityVerified' | 'linkedAnswer'> | null | undefined,
  isOwner: boolean,
): readonly string[] {
  if (!sale || !isOwner) return [];

  return [
    ...(sale.identityVerified ? ['sale.identification.done'] : []),
    ...(sale.linkedAnswer === 'NotLinked' ? ['sale.identification.notLinked'] : []),
  ];
}
