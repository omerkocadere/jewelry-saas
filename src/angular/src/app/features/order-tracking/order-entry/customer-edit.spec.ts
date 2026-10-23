import { describe, expect, it } from 'vitest';
import { customerEditOf, type SavedCustomer } from './customer-edit';

const ahmet: SavedCustomer = {
  key: '+905321112233|ahmetornek',
  name: 'Ahmet ornek',
  phone: '+905321112233',
  others: 3,
};

describe('customerEditOf', () => {
  it('says nothing while the name and phone are the order’s own', () => {
    const typed = { name: 'Ahmet ornek', phone: '+905321112233' };
    expect(customerEditOf(ahmet, typed, { ...typed, customerKey: ahmet.key })).toBeNull();
  });

  // "Ahmet ornek" made "Ahmet Örnek": the same customer, set right on their other orders too.
  it('tells of the other orders a spelling fix sets right', () => {
    const typed = { name: 'Ahmet Örnek', phone: '+905321112233' };
    expect(customerEditOf(ahmet, typed, { ...typed, customerKey: ahmet.key })).toEqual({
      kind: 'spelling',
      others: 3,
    });
  });

  it('asks when the name or phone is another customer’s', () => {
    const typed = { name: 'Mehmet Yılmaz', phone: '+905321112233' };
    expect(
      customerEditOf(ahmet, typed, { ...typed, customerKey: '+905321112233|mehmetyilmaz' }),
    ).toEqual({
      kind: 'ask',
      others: 3,
    });
  });

  it('asks nothing of a customer with no other order', () => {
    const typed = { name: 'Mehmet Yılmaz', phone: '+905321112233' };
    expect(
      customerEditOf({ ...ahmet, others: 0 }, typed, { ...typed, customerKey: 'other' }),
    ).toBeNull();
  });

  // An answer about the name typed before this one is no answer: wait for this name's.
  it('waits for the key of the name and phone typed now', () => {
    const typed = { name: 'Mehmet Yılmaz', phone: '+905321112233' };
    expect(
      customerEditOf(ahmet, typed, { name: 'Mehmet', phone: '+905321112233', customerKey: 'x' }),
    ).toBeNull();
    expect(customerEditOf(ahmet, typed, undefined)).toBeNull();
  });

  // An order saved before customers had keys belongs to no customer: nothing moves with it.
  it('asks nothing of an order without a customer key', () => {
    const typed = { name: 'Mehmet Yılmaz', phone: '+905321112233' };
    expect(customerEditOf({ ...ahmet, key: '' }, typed, { ...typed, customerKey: 'x' })).toBeNull();
  });
});
