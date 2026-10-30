import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, type Routes } from '@angular/router';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { SessionStore } from '@core/state';
import { describe, expect, it } from 'vitest';
import { moduleGuard } from './module.guard';
import { tenantRoleGuard } from './tenant-role.guard';

@Component({ template: '' })
class Stub {}

/** The online orders as `app.routes.ts` guards them, and the counter's home to fall back to. */
const routes: Routes = [
  {
    path: 'marketplace/ikas',
    canMatch: [tenantRoleGuard, moduleGuard('Marketplace')],
    component: Stub,
  },
  { path: 'home', component: Stub },
];

/** Where `/marketplace/ikas` lands for one signed-in session. */
async function landing(
  roles: string[],
  modules: TenantModule[],
  isImpersonating = false,
): Promise<string> {
  TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'u@example.com',
    roles,
    enabledModules: modules,
    isImpersonating,
  } as unknown as UserProfileDto);
  const router = TestBed.inject(Router);
  await router.navigateByUrl('/marketplace/ikas');
  return router.url;
}

/**
 * The online orders' endpoints answer a tenant's own people (`AnyTenantRolePolicy`). A platform admin
 * passes the module gate — no plan to check — but has no tenant, so the screen could only fail.
 */
describe('tenantRoleGuard', () => {
  it("lets a tenant's own people in", async () => {
    expect(await landing([AppRoles.StoreStaff], ['Marketplace'])).toBe('/marketplace/ikas');
  });

  it('sends a platform admin, who has no tenant, to their start screen', async () => {
    expect(await landing([AppRoles.SuperAdmin], [])).toBe('/home');
  });

  /** Impersonating, the session is the tenant user's — its role and its plan. */
  it('lets a platform admin in while they act as one of the tenant', async () => {
    expect(await landing([AppRoles.TenantAdmin], ['Marketplace'], true)).toBe('/marketplace/ikas');
  });
});
