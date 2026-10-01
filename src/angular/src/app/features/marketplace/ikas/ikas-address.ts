import type { IkasAddressDto } from '@core/api/models';

/** "Ad Soyad", or nothing — an address ikas has only a company for is not a person's. */
export function personOf(address: IkasAddressDto): string {
  return [address.firstName, address.lastName].filter(Boolean).join(' ');
}

/** "Kadıköy / İstanbul / Türkiye" — whichever ikas has; a state only where there is no city. */
export function placeOf(address: IkasAddressDto): string {
  return [address.district, address.city ?? address.state, address.country]
    .filter(Boolean)
    .join(' / ');
}

/**
 * What makes a parcel's address the bill's: who it is for, how to reach them, where. The tax fields are
 * left out — they belong to the bill alone, and a shipping address never carries them.
 */
const DELIVERY_FIELDS = [
  'firstName',
  'lastName',
  'company',
  'phone',
  'addressLine1',
  'addressLine2',
  'postalCode',
  'district',
  'city',
  'state',
  'country',
] as const satisfies readonly (keyof IkasAddressDto)[];

/** The parcel goes where the bill goes — so the drawer says so once instead of printing it twice. */
export function sameAddress(
  billing: IkasAddressDto | null | undefined,
  shipping: IkasAddressDto | null | undefined,
): boolean {
  if (!billing || !shipping) return false;
  return DELIVERY_FIELDS.every(
    (field) => (billing[field] ?? '').trim() === (shipping[field] ?? '').trim(),
  );
}
