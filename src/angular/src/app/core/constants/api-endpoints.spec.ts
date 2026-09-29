import { describe, expect, it } from 'vitest';
import { isPriceScreenEndpoint } from './api-endpoints';

describe('isPriceScreenEndpoint', () => {
  it('knows the routes a TV calls under its own cookie', () => {
    expect(isPriceScreenEndpoint('https://api.kuyumsmart.com/api/PriceScreens/screen')).toBe(true);
    expect(isPriceScreenEndpoint('/api/PriceScreens/screen/stream')).toBe(true);
    expect(isPriceScreenEndpoint('/api/PriceScreens/screen/pairing/complete')).toBe(true);
  });

  /** The admin's own routes are a staff session: a 401 there is an expired session, as anywhere else. */
  it('leaves the admin routes to the ordinary session rules', () => {
    expect(isPriceScreenEndpoint('/api/PriceScreens')).toBe(false);
    expect(isPriceScreenEndpoint('/api/PriceScreens/12')).toBe(false);
    expect(isPriceScreenEndpoint('/api/PriceScreens/screenshots')).toBe(false);
  });
});
