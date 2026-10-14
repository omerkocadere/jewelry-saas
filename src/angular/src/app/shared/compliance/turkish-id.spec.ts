import { describe, expect, it } from 'vitest';
import { isValidTaxNumber, isValidTurkishId } from './turkish-id';

describe('isValidTurkishId', () => {
  it.each(['10000000146', '12345678950'])('accepts %s', (number) => {
    expect(isValidTurkishId(number)).toBe(true);
  });

  it.each([
    ['wrong check digits', '12345678901'],
    ['a leading zero', '02345678950'],
    ['ten digits', '1234567895'],
    ['a letter', '1234567895a'],
    ['nothing', ''],
  ])('refuses %s', (_why, number) => {
    expect(isValidTurkishId(number)).toBe(false);
  });
});

describe('isValidTaxNumber', () => {
  // The same vectors as the backend's `TurkishIdNumberTests`: a number refused here is one the server refuses.
  it.each(['1234567890', '0010013214', '4790011374', '8590107883', '1111111114'])(
    'accepts the VKN %s',
    (number) => {
      expect(isValidTaxNumber(number)).toBe(true);
    },
  );

  it('accepts the TCKN a sole proprietor is taxed under', () => {
    expect(isValidTaxNumber('12345678950')).toBe(true);
  });

  it.each([
    ['a wrong VKN check digit', '1234567891'],
    ['a wrong TCKN check digit', '12345678901'],
    ['nine digits', '123456789'],
    ['a letter', '123456789a'],
    ['nothing', ''],
  ])('refuses %s', (_why, number) => {
    expect(isValidTaxNumber(number)).toBe(false);
  });
});
