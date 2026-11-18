import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, type Routes } from '@angular/router';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { SessionStore } from '@core/state';
import { describe, expect, it } from 'vitest';
import { moduleGuard } from './module.guard';

@Component({ template: '' })
class Stub {}

/**
 * The app's shape: a profile behind nothing and the online orders behind `Marketplace`, then the counter
 * as one group behind `Core` — last, as in `app.routes.ts`.
 */
const routes: Routes = [
  { path: 'profile', component: Stub },
  { path: 'marketplace/ikas', canMatch: [moduleGuard('Marketplace')], component: Stub },
  {
    path: '',
    canMatch: [moduleGuard('Core')],
    children: [
      { path: 'home', component: Stub },
      { path: 'products', component: Stub },
    ],
  },
  { path: '**', redirectTo: 'home' },
];

/** Where the router ends up for each URL, for one signed-in session. */
async function landings(
  role: string,
  modules: TenantModule[],
  ...urls: string[]
): Promise<string[]> {
  TestBed.configureTestingModule({ providers: [provideRouter(routes)] });
  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'u@example.com',
    roles: [role],
    enabledModules: modules,
  } as unknown as UserProfileDto);
  const router = TestBed.inject(Router);
  const landed: string[] = [];
  for (const url of urls) {
    await router.navigateByUrl(url);
    landed.push(router.url);
  }
  return landed;
}

describe('moduleGuard', () => {
  it('sends an online-orders-only tenant from the counter, and from the fallback, to its orders', async () => {
    expect(
      await landings(
        AppRoles.StoreStaff,
        ['Marketplace'],
        '/products',
        '/home',
        '/nowhere',
        '/marketplace/ikas',
      ),
    ).toEqual(['/marketplace/ikas', '/marketplace/ikas', '/marketplace/ikas', '/marketplace/ikas']);
  });

  /** The counter's guard redirects; the screens every plan keeps match before it is asked. */
  it('leaves an online-orders-only tenant its profile', async () => {
    expect(await landings(AppRoles.StoreStaff, ['Marketplace'], '/profile')).toEqual(['/profile']);
  });

  it('sends a counter-only tenant from the online orders home', async () => {
    expect(
      await landings(AppRoles.TenantAdmin, ['Core'], '/marketplace/ikas', '/products'),
    ).toEqual(['/home', '/products']);
  });

  it('sends a tenant with no plan to its profile, never round in a loop', async () => {
    expect(await landings(AppRoles.TenantAdmin, [], '/home', '/marketplace/ikas')).toEqual([
      '/profile',
      '/profile',
    ]);
  });

  it('never stops a platform admin, who has no plan', async () => {
    expect(await landings(AppRoles.SuperAdmin, [], '/products', '/home')).toEqual([
      '/products',
      '/home',
    ]);
  });
});
