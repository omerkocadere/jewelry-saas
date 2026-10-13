import { describe, expect, it } from 'vitest';
import { identificationNotes } from './identification-notes';

const IDENTIFIED = { identityVerified: true, linkedAnswer: null } as const;
const NOT_LINKED = { identityVerified: false, linkedAnswer: 'NotLinked' } as const;
const PLAIN = { identityVerified: false, linkedAnswer: null } as const;

describe('identificationNotes', () => {
  it('tells the owner a fiş was identified', () => {
    expect(identificationNotes(IDENTIFIED, true)).toEqual(['sale.identification.done']);
  });

  it('tells the owner the seller marked earlier transactions as not linked', () => {
    expect(identificationNotes(NOT_LINKED, true)).toEqual(['sale.identification.notLinked']);
  });

  it('says both when a fiş carries both', () => {
    expect(
      identificationNotes({ identityVerified: true, linkedAnswer: 'NotLinked' }, true),
    ).toEqual(['sale.identification.done', 'sale.identification.notLinked']);
  });

  it('says nothing about a fiş that needed neither', () => {
    expect(identificationNotes(PLAIN, true)).toEqual([]);
    expect(identificationNotes({ identityVerified: false, linkedAnswer: 'Linked' }, true)).toEqual(
      [],
    );
  });

  it('says nothing to anyone but the owner', () => {
    expect(identificationNotes(IDENTIFIED, false)).toEqual([]);
    expect(identificationNotes(NOT_LINKED, false)).toEqual([]);
  });

  it('says nothing while the fiş is still loading', () => {
    expect(identificationNotes(undefined, true)).toEqual([]);
  });
});
