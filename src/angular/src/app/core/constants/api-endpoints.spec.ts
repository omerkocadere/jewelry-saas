import { describe, expect, it } from 'vitest';
import { isCredentialEndpoint } from './api-endpoints';

describe('isCredentialEndpoint', () => {
  // Their 401 is "wrong e-mail or password", which the form says itself; the session goes on.
  it('names the two endpoints a signed-out visitor sends credentials to', () => {
    expect(isCredentialEndpoint('/api/Users/login')).toBe(true);
    expect(isCredentialEndpoint('https://app.kuyumsmart.com.tr/api/Users/register')).toBe(true);
  });

  // Identity's bundle is unmapped; a 401 under its old prefix is a session that ended, like any other.
  it('no longer exempts the retired Identity routes', () => {
    expect(isCredentialEndpoint('/api/Users/identity/manage/info')).toBe(false);
    expect(isCredentialEndpoint('/api/Users/identity/login')).toBe(false);
  });

  // A wrong current password answers 400, not 401, so the password change needs no exemption.
  it('leaves the password change to the ordinary 401 rule', () => {
    expect(isCredentialEndpoint('/api/Users/change-password')).toBe(false);
  });

  it('matches whole paths, not prefixes', () => {
    expect(isCredentialEndpoint('/api/Users/register-device')).toBe(false);
    expect(isCredentialEndpoint('/api/Users/login/')).toBe(false);
  });
});
