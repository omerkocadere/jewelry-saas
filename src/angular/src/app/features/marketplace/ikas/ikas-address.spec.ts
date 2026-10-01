import type { IkasAddressDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { personOf, placeOf, sameAddress } from './ikas-address';

const HOME: IkasAddressDto = {
  firstName: 'Başak',
  lastName: 'Kunalı',
  company: null,
  taxNumber: null,
  taxOffice: null,
  identityNumber: null,
  phone: '05323200741',
  addressLine1: 'Ataköy 2-5-6. Kısım',
  addressLine2: 'Daire 25',
  postalCode: '34118',
  district: 'Bakırköy',
  city: 'İstanbul',
  state: null,
  country: 'Türkiye',
};

describe('ikas addresses', () => {
  it('names the person, or nothing for a company alone', () => {
    expect(personOf(HOME)).toBe('Başak Kunalı');
    expect(personOf({ ...HOME, firstName: null, lastName: null, company: 'Maryle Ltd' })).toBe('');
  });

  it('places it from the district out, a state only where there is no city', () => {
    expect(placeOf(HOME)).toBe('Bakırköy / İstanbul / Türkiye');
    expect(placeOf({ ...HOME, city: null, state: 'Marmara' })).toBe('Bakırköy / Marmara / Türkiye');
  });

  /** Where the parcel goes is usually where the bill goes — then it is said once, not printed twice. */
  it('knows a parcel going to the billing address', () => {
    expect(sameAddress(HOME, { ...HOME })).toBe(true);
    // The tax fields belong to the bill alone; a parcel's address never carries them.
    expect(sameAddress({ ...HOME, taxNumber: '1234567890', taxOffice: 'Bakırköy' }, HOME)).toBe(
      true,
    );
  });

  it('tells a different address, a different recipient or a different phone apart', () => {
    expect(sameAddress(HOME, { ...HOME, addressLine2: 'Daire 26' })).toBe(false);
    expect(sameAddress(HOME, { ...HOME, firstName: 'Ayşe' })).toBe(false);
    expect(sameAddress(HOME, { ...HOME, phone: '05320000000' })).toBe(false);
  });

  it('never calls a missing address the same', () => {
    expect(sameAddress(null, HOME)).toBe(false);
    expect(sameAddress(HOME, null)).toBe(false);
  });
});
