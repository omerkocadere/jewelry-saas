import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { SessionStore } from '@core/state';
import { describe, expect, it } from 'vitest';
import { CreditWalletStore } from './credit-wallet.store';

/** The credit calls the store makes on its own, for a TenantAdmin on a plan with these modules. */
function creditCallsFor(modules: TenantModule[]): string[] {
  TestBed.configureTestingModule({
    providers: [CreditWalletStore, provideHttpClient(), provideHttpClientTesting()],
  });
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'u@example.com',
    roles: [AppRoles.TenantAdmin],
    enabledModules: modules,
  } as unknown as UserProfileDto);

  TestBed.inject(CreditWalletStore).connectTenant(signal(undefined));
  TestBed.tick();

  return TestBed.inject(HttpTestingController)
    .match(() => true)
    .map((request) => request.request.url);
}

describe('CreditWalletStore', () => {
  it('reads the wallet on a plan with the counter, where AI Studio lives', () => {
    expect(creditCallsFor(['Core']).length).toBeGreaterThan(0);
  });

  it('asks nothing on a plan without it — every credit endpoint would answer 403', () => {
    expect(creditCallsFor(['Marketplace'])).toEqual([]);
  });
});
