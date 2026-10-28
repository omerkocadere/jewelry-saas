import { describe, expect, it } from 'vitest';
import { customerClash } from './customer-clash';

const typed = { name: 'Mehmet Yılmaz', phone: '0533 444 55 66' };
const mehmet = { id: 7, name: 'Mehmet Yılmaz', allOrders: 3 };

describe('customerClash', () => {
  it('names the other customer already recorded under the phone and name typed', () => {
    expect(customerClash(4, typed, { ...typed, customer: mehmet })).toEqual(mehmet);
  });

  it('says nothing of the record being edited itself', () => {
    expect(customerClash(7, typed, { ...typed, customer: mehmet })).toBeNull();
  });

  it('says nothing when nobody holds that phone and name', () => {
    expect(customerClash(4, typed, { ...typed, customer: null })).toBeNull();
  });

  // An answer about the name typed before this one decides nothing: wait for this name's.
  it('waits for the answer about what is typed now', () => {
    expect(
      customerClash(4, typed, { name: 'Mehmet', phone: typed.phone, customer: mehmet }),
    ).toBeNull();
    expect(customerClash(4, typed, undefined)).toBeNull();
    expect(customerClash(4, undefined, { ...typed, customer: mehmet })).toBeNull();
  });

  it('on a new customer, names anyone already recorded', () => {
    expect(customerClash(null, typed, { ...typed, customer: mehmet })).toEqual(mehmet);
  });
});
