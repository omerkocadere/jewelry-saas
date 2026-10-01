import { describe, expect, it } from 'vitest';
import { fold, searchHint } from './ikas-search-hint';

const BASAK = {
  orderNumber: '3943',
  customerName: 'Başak Kunalı',
  customerPhone: '05323200741',
  customerEmail: 'customer1@yahoo.com',
};

/**
 * ikas's search also reads the phone and the e-mail, which the list does not show — so "20" brought
 * back eight orders whose numbers and names have no "20" in them. The row says what it matched.
 */
describe('searchHint', () => {
  it('folds the way ikas does', () => {
    expect(fold('Başak İREM Ahıska Çiğdem')).toBe('basak irem ahiska cigdem');
  });

  it('shows the phone when the digits were found there', () => {
    expect(searchHint(BASAK, '20')).toEqual({ field: 'phone', value: '05323200741' });
  });

  it('shows the e-mail when the text was found there', () => {
    expect(searchHint(BASAK, 'yahoo')).toEqual({
      field: 'email',
      value: 'customer1@yahoo.com',
    });
  });

  it('says nothing when the row already shows the match', () => {
    expect(searchHint(BASAK, '#3943')).toBeNull();
    expect(searchHint(BASAK, 'başak')).toBeNull();
    expect(searchHint({ ...BASAK, orderNumber: '3920' }, '20')).toBeNull();
  });

  it('points at the phone for a word of a name-and-number search the row does not show', () => {
    expect(searchHint(BASAK, 'Başak 3200')).toEqual({ field: 'phone', value: '05323200741' });
  });

  it('says nothing without a search, or for a match it cannot see', () => {
    expect(searchHint(BASAK, undefined)).toBeNull();
    expect(searchHint(BASAK, '  ')).toBeNull();
    expect(searchHint({ ...BASAK, customerPhone: null, customerEmail: null }, '20')).toBeNull();
  });
});
